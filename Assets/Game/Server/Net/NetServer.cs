using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Game.Server.Core;
using Game.Server.Gameplay;

namespace Game.Server.Net
{
    /// <summary>
    /// 联机权威服务器（最小实现）：自己持有一个权威 <see cref="World"/>（挂 <see cref="BattleScenario.PlayerSystemNames"/> 管线），
    /// 宿主按固定 tick（<see cref="NetProtocol.TickSeconds"/>）调用 <see cref="Update"/>：
    ///   1. 处理后台线程收集到的入站消息：Hello → 为这个玩家创建一个主控勇者（CreatePlayerHero）并回 Welcome；
    ///      Command → 把玩家指令塞给 <see cref="PlayerCommandSystem"/>；连接断开 → 销毁该玩家的勇者；
    ///   2. World.Update(dt) 结算一 tick（冷却、指令、攻击、击退、移动、死亡）；
    ///   3. 把整世界快照（World.Snapshot.ToText）广播给所有已加入的客户端。
    ///
    /// 线程约定：网络 I/O 在后台线程（监听线程 / 每连接一个读线程 + 一个写线程）；<see cref="World"/> 只在调用 Update 的线程上访问，
    /// 后台线程只往并发队列里放消息。World 不供外部直接改（只读查询除外）。
    /// </summary>
    public sealed class NetServer : IDisposable
    {
        private readonly object _clientsLock = new object();
        private readonly List<ClientConnection> _clients = new List<ClientConnection>();
        private readonly ConcurrentQueue<InboundMessage> _inbound = new ConcurrentQueue<InboundMessage>();
        private readonly Dictionary<int, Entity> _heroes = new Dictionary<int, Entity>();

        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;
        private int _nextConnectionId;
        private int _nextPlayerId = 1;
        private int _tick;
        private bool _disposed;

        /// <summary>权威世界（只在调用 Update 的线程上访问；外部只读查询请小心）。</summary>
        public World World { get; }

        /// <summary>实际监听端口（Start 之后有效）。</summary>
        public int Port { get; private set; }

        /// <summary>已经结算过的 tick 数。</summary>
        public int Tick => _tick;

        /// <summary>当前在线的玩家数（主线程读）。</summary>
        public int PlayerCount => _heroes.Count;

        public NetServer()
        {
            World = new World();
        }

        /// <summary>
        /// 挂上玩法系统管线并开始在指定端口监听（0 = 让系统分配临时端口）。
        /// 端口被占用等原因失败时返回 false（服务器仍可用 Dispose 清理）。
        /// </summary>
        public bool Start(int port)
        {
            if (_running)
                return true;

            BattleScenario.AddSystems(World, BattleScenario.PlayerSystemNames);

            try
            {
                _listener = new TcpListener(IPAddress.Any, port);
                _listener.Start();
            }
            catch (SocketException)
            {
                _listener = null;
                return false;
            }

            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _running = true;

            _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "EcsNetServer.Accept" };
            _acceptThread.Start();
            return true;
        }

        /// <summary>
        /// 驱动一个固定 tick：处理入站消息 → World.Update(deltaTime) → 广播整世界快照。
        /// 由宿主按固定步长调用（应在主线程），deltaTime 传 <see cref="NetProtocol.TickSeconds"/>。
        /// </summary>
        public void Update(float deltaTime)
        {
            if (!_running || _disposed)
                return;

            DrainInbound();
            World.Update(deltaTime);
            _tick++;
            BroadcastSnapshot();
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _running = false;

            try
            {
                _listener?.Stop();
            }
            catch (SocketException)
            {
            }
            _listener = null;

            List<ClientConnection> copy;
            lock (_clientsLock)
            {
                copy = new List<ClientConnection>(_clients);
                _clients.Clear();
            }
            for (int i = 0; i < copy.Count; i++)
                copy[i].Close();

            _heroes.Clear();

            try
            {
                World.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        // ---------------------------------------------------------------- 入站消息（主线程）

        private void DrainInbound()
        {
            while (_inbound.TryDequeue(out InboundMessage message))
            {
                ClientConnection connection;
                lock (_clientsLock)
                    connection = FindConnectionLocked(message.ConnectionId);
                if (connection == null)
                    continue;

                if (message.Closed)
                {
                    HandleDisconnected(connection);
                    continue;
                }

                switch (message.Type)
                {
                    case NetMessageType.Hello:
                        HandleHello(connection, message.Payload);
                        break;
                    case NetMessageType.Command:
                        HandleCommand(connection, message.Payload);
                        break;
                }
            }
        }

        private ClientConnection FindConnectionLocked(int connectionId)
        {
            for (int i = 0; i < _clients.Count; i++)
            {
                if (_clients[i].ConnectionId == connectionId)
                    return _clients[i];
            }
            return null;
        }

        private void HandleHello(ClientConnection connection, byte[] payload)
        {
            if (connection.PlayerId != 0)
                return; // 一个连接只处理一次 Hello

            if (!NetProtocol.TryDecodeHello(payload, out int version, out string playerName))
            {
                Reject(connection, "Hello 消息格式错误");
                return;
            }
            if (version != NetProtocol.Version)
            {
                Reject(connection, $"协议版本不一致（服务器 v{NetProtocol.Version}，客户端 v{version}）");
                return;
            }

            int playerId = _nextPlayerId++;
            Entity hero = BattleScenario.CreatePlayerHero(World, playerId);
            _heroes[playerId] = hero;
            connection.PlayerId = playerId;
            connection.PlayerName = playerName ?? string.Empty;

            // 先回 Welcome（带上自己的勇者实体 Id），本 tick 结束后的快照就会包含这个勇者
            connection.Enqueue(NetProtocol.BuildWelcomeFrame(playerId, hero.ToString(), NetProtocol.TickRate));
        }

        private void HandleCommand(ClientConnection connection, byte[] payload)
        {
            if (connection.PlayerId == 0)
                return; // 还没 Hello，忽略

            if (!NetProtocol.TryDecodeCommand(payload, out PlayerCommandType command))
                return;

            if (!_heroes.TryGetValue(connection.PlayerId, out Entity hero))
                return;
            if (!World.IsAlive(hero))
                return; // 已阵亡（实体已被死亡系统销毁）

            PlayerCommandSystem system = World.GetSystem<PlayerCommandSystem>();
            if (system != null)
                system.EnqueueCommand(hero, command);
        }

        private void HandleDisconnected(ClientConnection connection)
        {
            connection.Close();

            lock (_clientsLock)
                _clients.Remove(connection);

            int playerId = connection.PlayerId;
            connection.PlayerId = 0;
            if (playerId == 0)
                return;

            if (_heroes.TryGetValue(playerId, out Entity hero))
            {
                _heroes.Remove(playerId);
                if (World.IsAlive(hero))
                    World.DestroyEntity(hero);
            }
        }

        private void Reject(ClientConnection connection, string reason)
        {
            // 先把 Reject 帧放进发送队列再关闭：写线程会把队列里剩余的帧发完才退出
            connection.Enqueue(NetProtocol.BuildRejectFrame(reason));
            connection.Close();
        }

        private void BroadcastSnapshot()
        {
            if (_heroes.Count == 0)
                return;

            string text = World.CaptureSnapshot().ToText();
            byte[] frame = NetProtocol.BuildSnapshotFrame(_tick, text);

            lock (_clientsLock)
            {
                for (int i = 0; i < _clients.Count; i++)
                {
                    ClientConnection connection = _clients[i];
                    if (connection.PlayerId != 0)
                        connection.Enqueue(frame);
                }
            }
        }

        // ---------------------------------------------------------------- 后台线程：监听 / 收发

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient tcp;
                try
                {
                    tcp = _listener.AcceptTcpClient();
                }
                catch (SocketException)
                {
                    continue;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (InvalidOperationException)
                {
                    break;
                }

                try
                {
                    tcp.NoDelay = true;
                }
                catch (SocketException)
                {
                }

                int connectionId = Interlocked.Increment(ref _nextConnectionId);
                var connection = new ClientConnection(connectionId, tcp, EnqueueMessage, EnqueueClosed);
                lock (_clientsLock)
                    _clients.Add(connection);
            }
        }

        private void EnqueueMessage(ClientConnection connection, NetMessageType type, byte[] payload)
        {
            _inbound.Enqueue(new InboundMessage
            {
                ConnectionId = connection.ConnectionId,
                Type = type,
                Payload = payload,
            });
        }

        private void EnqueueClosed(ClientConnection connection)
        {
            _inbound.Enqueue(new InboundMessage
            {
                ConnectionId = connection.ConnectionId,
                Closed = true,
            });
        }

        private struct InboundMessage
        {
            public int ConnectionId;
            public NetMessageType Type;
            public byte[] Payload;
            public bool Closed;
        }

        /// <summary>一条 TCP 连接：一个读线程把帧交给服务器入站队列，一个写线程按顺序发送发送队列里的帧。</summary>
        private sealed class ClientConnection
        {
            private readonly TcpClient _tcp;
            private readonly NetworkStream _stream;
            private readonly BlockingCollection<byte[]> _outgoing = new BlockingCollection<byte[]>();
            private readonly Action<ClientConnection, NetMessageType, byte[]> _onMessage;
            private readonly Action<ClientConnection> _onClosed;
            private int _closed;

            public readonly int ConnectionId;

            /// <summary>服务器分配的 PlayerId；0 = 尚未 Hello。</summary>
            public int PlayerId;

            public string PlayerName = string.Empty;

            public ClientConnection(int connectionId, TcpClient tcp,
                Action<ClientConnection, NetMessageType, byte[]> onMessage, Action<ClientConnection> onClosed)
            {
                ConnectionId = connectionId;
                _tcp = tcp;
                _stream = tcp.GetStream();
                _onMessage = onMessage;
                _onClosed = onClosed;

                new Thread(ReaderLoop) { IsBackground = true, Name = "EcsNetServer.Read" }.Start();
                new Thread(WriterLoop) { IsBackground = true, Name = "EcsNetServer.Write" }.Start();
            }

            public void Enqueue(byte[] frame)
            {
                if (Volatile.Read(ref _closed) == 1)
                    return;
                try
                {
                    _outgoing.Add(frame);
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }
            }

            /// <summary>请求关闭：发送队列里的帧会先发完，写线程退出时关闭 socket（读线程随之结束）。</summary>
            public void Close()
            {
                if (Interlocked.Exchange(ref _closed, 1) == 1)
                    return;
                try
                {
                    _outgoing.CompleteAdding();
                }
                catch (ObjectDisposedException)
                {
                }
            }

            private void ReaderLoop()
            {
                try
                {
                    while (NetProtocol.TryReadFrame(_stream, out NetMessageType type, out byte[] payload))
                        _onMessage(this, type, payload);
                }
                catch (System.IO.IOException)
                {
                }
                catch (SocketException)
                {
                }
                catch (ObjectDisposedException)
                {
                }
                finally
                {
                    _onClosed(this);
                }
            }

            private void WriterLoop()
            {
                try
                {
                    foreach (byte[] frame in _outgoing.GetConsumingEnumerable())
                        _stream.Write(frame, 0, frame.Length);
                }
                catch (System.IO.IOException)
                {
                }
                catch (SocketException)
                {
                }
                catch (ObjectDisposedException)
                {
                }
                finally
                {
                    try
                    {
                        _stream.Close();
                    }
                    catch (Exception)
                    {
                    }
                    try
                    {
                        _tcp.Close();
                    }
                    catch (Exception)
                    {
                    }
                }
            }
        }
    }
}