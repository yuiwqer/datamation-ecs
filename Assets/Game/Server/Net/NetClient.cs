using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using Game.Server.Gameplay;

namespace Game.Server.Net
{
    /// <summary>联机客户端连接状态。</summary>
    public enum NetClientState
    {
        /// <summary>尚未连接 / 已断开。</summary>
        Disconnected = 0,

        /// <summary>正在连接（或已连上但还没收到 Welcome）。</summary>
        Connecting = 1,

        /// <summary>已收到 Welcome：拿到 PlayerId 与自己的勇者实体 Id。</summary>
        Connected = 2,

        /// <summary>连接失败 / 被拒绝 / 中途断开（原因见 <see cref="NetClient.FailureReason"/>）。</summary>
        Failed = 3,
    }

    /// <summary>
    /// 联机客户端（最小实现）：后台线程负责 TCP 连接、读帧、写帧；主线程只查询状态、取最新快照、把指令放进发送队列。
    /// 连上后第一条帧是 Hello（协议版本 + 玩家名）；服务器回 Welcome 后状态变 <see cref="NetClientState.Connected"/>；
    /// 之后的 Snapshot 帧进入快照队列（<see cref="TryDequeueLatestSnapshot"/> 只取最新一份）。
    /// </summary>
    public sealed class NetClient : IDisposable
    {
        private const int ConnectTimeoutMilliseconds = 4000;

        private readonly ConcurrentQueue<string> _snapshots = new ConcurrentQueue<string>();
        private readonly BlockingCollection<byte[]> _outgoing = new BlockingCollection<byte[]>();

        private TcpClient _tcp;
        private NetworkStream _stream;
        private Thread _readThread;
        private Thread _writeThread;
        private int _state = (int)NetClientState.Disconnected;
        private volatile string _failureReason = string.Empty;
        private int _playerId;
        private int _tickRate;
        private volatile string _heroEntityId = string.Empty;
        private int _lastSnapshotTick;
        private int _disposed;

        public NetClientState State => (NetClientState)Volatile.Read(ref _state);

        /// <summary>Failed 时的原因（中文，可直接展示）；其他状态为空串。</summary>
        public string FailureReason => _failureReason;

        /// <summary>服务器分配的玩家编号（收到 Welcome 后有效，从 1 开始）。</summary>
        public int PlayerId => _playerId;

        /// <summary>服务器 tick 频率（收到 Welcome 后有效）。</summary>
        public int TickRate => _tickRate;

        /// <summary>自己的勇者实体 Id（收到 Welcome 后有效）。</summary>
        public string HeroEntityId => _heroEntityId;

        /// <summary>是否已收到 Welcome。</summary>
        public bool IsWelcomed => !string.IsNullOrEmpty(_heroEntityId);

        /// <summary>最近收到的快照 tick。</summary>
        public int LastSnapshotTick => _lastSnapshotTick;

        /// <summary>开始连接主机（异步，不阻塞调用线程）；结果通过 <see cref="State"/> 查询。</summary>
        public void Connect(string host, int port, string playerName)
        {
            if (_disposed != 0 || State != NetClientState.Disconnected)
                return;

            _failureReason = string.Empty;
            _heroEntityId = string.Empty;
            _playerId = 0;
            _tickRate = 0;
            SetState(NetClientState.Connecting);

            string targetHost = string.IsNullOrEmpty(host) ? "127.0.0.1" : host;
            string name = string.IsNullOrEmpty(playerName) ? "玩家" : playerName;
            _readThread = new Thread(() => ConnectAndRead(targetHost, port, name)) { IsBackground = true, Name = "EcsNetClient.Read" };
            _readThread.Start();
        }

        /// <summary>取走所有已收到但还没处理的快照里最新的一份；没有新的返回 false。</summary>
        public bool TryDequeueLatestSnapshot(out string snapshotText)
        {
            snapshotText = null;
            while (_snapshots.TryDequeue(out string next))
                snapshotText = next;
            return snapshotText != null;
        }

        /// <summary>发一条玩家指令；只在已连接（收到 Welcome）时发得出去，否则返回 false。</summary>
        public bool SendCommand(PlayerCommandType command)
        {
            if (State != NetClientState.Connected)
                return false;
            try
            {
                _outgoing.Add(NetProtocol.BuildCommandFrame(command));
                return true;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        /// <summary>断开连接（不阻塞）。之后 State 变回 Disconnected。</summary>
        public void Disconnect()
        {
            try
            {
                _outgoing.CompleteAdding();
            }
            catch (ObjectDisposedException)
            {
            }
            try
            {
                _stream?.Close();
            }
            catch (Exception)
            {
            }
            try
            {
                _tcp?.Close();
            }
            catch (Exception)
            {
            }

            if (State != NetClientState.Failed)
                SetState(NetClientState.Disconnected);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
                return;

            Disconnect();
        }

        // ---------------------------------------------------------------- 后台线程

        private void ConnectAndRead(string host, int port, string playerName)
        {
            var tcp = new TcpClient();
            try
            {
                IAsyncResult ar = tcp.BeginConnect(host, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(ConnectTimeoutMilliseconds))
                {
                    tcp.Close();
                    Fail("连接主机的超时（" + host + ":" + port + "）");
                    return;
                }
                try
                {
                    tcp.EndConnect(ar);
                }
                catch (SocketException)
                {
                    tcp.Close();
                    Fail("无法连接主机（" + host + ":" + port + "）");
                    return;
                }
                catch (ObjectDisposedException)
                {
                    tcp.Close();
                    Fail("连接已取消");
                    return;
                }

                tcp.NoDelay = true;
                _tcp = tcp;
                _stream = tcp.GetStream();

                _writeThread = new Thread(WriterLoop) { IsBackground = true, Name = "EcsNetClient.Write" };
                _writeThread.Start();
                _outgoing.Add(NetProtocol.BuildHelloFrame(playerName));

                while (true)
                {
                    if (!NetProtocol.TryReadFrame(_stream, out NetMessageType type, out byte[] payload))
                        break;

                    switch (type)
                    {
                        case NetMessageType.Welcome:
                            if (NetProtocol.TryDecodeWelcome(payload, out int playerId, out string heroId, out int tickRate))
                            {
                                _playerId = playerId;
                                _tickRate = tickRate;
                                _lastSnapshotTick = 0;
                                _heroEntityId = heroId ?? string.Empty;
                                _failureReason = string.Empty;
                                SetState(NetClientState.Connected);
                            }
                            break;

                        case NetMessageType.Snapshot:
                            if (NetProtocol.TryDecodeSnapshot(payload, out int tick, out string text))
                            {
                                _lastSnapshotTick = tick;
                                _snapshots.Enqueue(text);
                            }
                            break;

                        case NetMessageType.Reject:
                            if (NetProtocol.TryDecodeReject(payload, out string reason))
                                Fail("主机拒绝加入：" + reason);
                            else
                                Fail("主机拒绝加入");
                            return;
                    }
                }

                // 读循环结束（对端关闭 / 网络断开）
                NetClientState state = State;
                if (state == NetClientState.Connected)
                    Fail("与主机的连接已断开");
                else if (state == NetClientState.Connecting)
                    Fail("连接被主机关闭");
            }
            catch (ObjectDisposedException)
            {
                // 主动 Disconnect 时可能抛这个：不算失败
                if (State == NetClientState.Connecting || State == NetClientState.Connected)
                    SetState(NetClientState.Disconnected);
            }
            catch (Exception e)
            {
                if (State == NetClientState.Connecting || State == NetClientState.Connected)
                    Fail("连接异常：" + e.Message);
            }
            finally
            {
                try
                {
                    _stream?.Close();
                }
                catch (Exception)
                {
                }
                try
                {
                    tcp.Close();
                }
                catch (Exception)
                {
                }
                try
                {
                    _outgoing.CompleteAdding();
                }
                catch (Exception)
                {
                }
            }
        }

        private void WriterLoop()
        {
            try
            {
                foreach (byte[] frame in _outgoing.GetConsumingEnumerable())
                {
                    NetworkStream stream = _stream;
                    if (stream == null)
                        break;
                    stream.Write(frame, 0, frame.Length);
                }
            }
            catch (IOException)
            {
            }
            catch (SocketException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private void Fail(string reason)
        {
            _failureReason = reason ?? string.Empty;
            SetState(NetClientState.Failed);
        }

        private void SetState(NetClientState state)
        {
            Interlocked.Exchange(ref _state, (int)state);
        }
    }
}