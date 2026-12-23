using System;
using System.IO;
using System.Text;
using Game.Server.Gameplay;

namespace Game.Server.Net
{
    /// <summary>联机协议的消息类型（帧第 1 字节）。</summary>
    public enum NetMessageType : byte
    {
        /// <summary>客户端 → 服务器：加入房间（协议版本 + 玩家名）。</summary>
        Hello = 1,

        /// <summary>服务器 → 客户端：分配 PlayerId 与自己的勇者实体 Id，并告知服务器 tick 频率。</summary>
        Welcome = 2,

        /// <summary>客户端 → 服务器：玩家指令（攻击 / 喝药）。</summary>
        Command = 3,

        /// <summary>服务器 → 客户端：某个 tick 的整世界快照文本（WorldSnapshot.ToText）。</summary>
        Snapshot = 4,

        /// <summary>服务器 → 客户端：拒接（版本不一致等），随后断开。</summary>
        Reject = 5,
    }

    /// <summary>
    /// 联机最小协议（TCP）：每帧 = int32 小端长度 | 1 字节消息类型 | 负载。
    /// 负载用 BinaryWriter 的 UTF-8 7 位前缀长度写字符串；解码容错（格式错返回 false，不抛异常）。
    /// 服务器权威：客户端只发 Hello / Command，服务器下发 Welcome / Snapshot / Reject。
    /// </summary>
    public static class NetProtocol
    {
        /// <summary>协议版本（Hello 里带，与服务器不一致会被 Reject）。</summary>
        public const int Version = 1;

        /// <summary>默认 TCP 端口。</summary>
        public const int DefaultPort = 7777;

        /// <summary>服务器逻辑 tick 频率（Hz）：固定 30，一 tick 一次 World.Update 并广播一次快照。</summary>
        public const int TickRate = 30;

        /// <summary>一个 tick 的固定时长（秒），传给 World.Update 的 deltaTime。</summary>
        public const float TickSeconds = 1f / TickRate;

        /// <summary>单帧最大字节数（防坏数据把内存吃光）。</summary>
        public const int MaxFrameBytes = 1024 * 1024;

        // ---------------------------------------------------------------- 组帧

        public static byte[] BuildHelloFrame(string playerName)
        {
            byte[] payload = Write(w =>
            {
                w.Write(Version);
                w.Write(playerName ?? string.Empty);
            });
            return BuildFrame(NetMessageType.Hello, payload);
        }

        public static byte[] BuildWelcomeFrame(int playerId, string heroEntityId, int tickRate)
        {
            byte[] payload = Write(w =>
            {
                w.Write(playerId);
                w.Write(heroEntityId ?? string.Empty);
                w.Write(tickRate);
            });
            return BuildFrame(NetMessageType.Welcome, payload);
        }

        public static byte[] BuildCommandFrame(PlayerCommandType command)
        {
            byte[] payload = Write(w => w.Write((byte)command));
            return BuildFrame(NetMessageType.Command, payload);
        }

        public static byte[] BuildSnapshotFrame(int tick, string snapshotText)
        {
            byte[] payload = Write(w =>
            {
                w.Write(tick);
                w.Write(snapshotText ?? string.Empty);
            });
            return BuildFrame(NetMessageType.Snapshot, payload);
        }

        public static byte[] BuildRejectFrame(string reason)
        {
            byte[] payload = Write(w => w.Write(reason ?? string.Empty));
            return BuildFrame(NetMessageType.Reject, payload);
        }

        private static byte[] BuildFrame(NetMessageType type, byte[] payload)
        {
            int payloadLength = payload != null ? payload.Length : 0;
            var frame = new byte[5 + payloadLength];
            WriteInt32(frame, 0, payloadLength + 1);
            frame[4] = (byte)type;
            if (payloadLength > 0)
                Buffer.BlockCopy(payload, 0, frame, 5, payloadLength);
            return frame;
        }

        // ---------------------------------------------------------------- 读帧

        /// <summary>
        /// 从流里读一帧（阻塞直到读满一帧或流结束）。流结束 / 帧不完整 / 长度非法时返回 false。
        /// 返回的 payload 是新数组，调用方可直接持有。
        /// </summary>
        public static bool TryReadFrame(Stream stream, out NetMessageType type, out byte[] payload)
        {
            type = 0;
            payload = null;
            if (stream == null)
                return false;

            var header = new byte[4];
            if (ReadFull(stream, header, 0, 4) != 4)
                return false;

            int length = ReadInt32(header, 0);
            if (length < 1 || length > MaxFrameBytes)
                return false;

            var body = new byte[length];
            if (ReadFull(stream, body, 0, length) != length)
                return false;

            type = (NetMessageType)body[0];
            payload = new byte[length - 1];
            if (length > 1)
                Buffer.BlockCopy(body, 1, payload, 0, length - 1);
            return true;
        }

        // ---------------------------------------------------------------- 解码负载

        public static bool TryDecodeHello(byte[] payload, out int version, out string playerName)
        {
            version = 0;
            playerName = string.Empty;
            if (payload == null)
                return false;
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(payload), Encoding.UTF8))
                {
                    version = reader.ReadInt32();
                    playerName = reader.ReadString();
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool TryDecodeWelcome(byte[] payload, out int playerId, out string heroEntityId, out int tickRate)
        {
            playerId = 0;
            heroEntityId = string.Empty;
            tickRate = 0;
            if (payload == null)
                return false;
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(payload), Encoding.UTF8))
                {
                    playerId = reader.ReadInt32();
                    heroEntityId = reader.ReadString();
                    tickRate = reader.ReadInt32();
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool TryDecodeCommand(byte[] payload, out PlayerCommandType command)
        {
            command = default;
            if (payload == null || payload.Length < 1)
                return false;
            command = (PlayerCommandType)payload[0];
            return command == PlayerCommandType.Attack || command == PlayerCommandType.Potion;
        }

        public static bool TryDecodeSnapshot(byte[] payload, out int tick, out string snapshotText)
        {
            tick = 0;
            snapshotText = string.Empty;
            if (payload == null)
                return false;
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(payload), Encoding.UTF8))
                {
                    tick = reader.ReadInt32();
                    snapshotText = reader.ReadString();
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool TryDecodeReject(byte[] payload, out string reason)
        {
            reason = string.Empty;
            if (payload == null)
                return false;
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(payload), Encoding.UTF8))
                {
                    reason = reader.ReadString();
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ---------------------------------------------------------------- 小工具

        private static byte[] Write(Action<BinaryWriter> write)
        {
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
                    write(writer);
                return stream.ToArray();
            }
        }

        private static void WriteInt32(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
            buffer[offset + 3] = (byte)(value >> 24);
        }

        private static int ReadInt32(byte[] buffer, int offset)
        {
            return buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16) | (buffer[offset + 3] << 24);
        }

        private static int ReadFull(Stream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read;
                try
                {
                    read = stream.Read(buffer, offset + total, count - total);
                }
                catch (IOException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                if (read <= 0)
                    break;
                total += read;
            }
            return total;
        }
    }
}