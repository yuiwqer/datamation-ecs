using System;
using Game.Client.Common;
using Game.Server.Core;
using Game.Server.Gameplay;
using Game.Server.Net;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.Client.Service
{
    /// <summary>
    /// 联机服务（客户端 + 进程内主机）：负责与权威服务器（本进程 Host 的 NetServer，或独立运行的服务器）的连接与每帧驱动。
    ///   • <see cref="StartHost"/>：本进程当房主——启动 NetServer（TCP 监听 + 权威世界），再以客户端身份连 127.0.0.1；
    ///     服务器 tick 在本服务 Update 里按固定 30 Hz 驱动（<see cref="Time.unscaledDeltaTime"/> 累加，不受 timeScale 影响）。
    ///   • <see cref="Join"/>：连另一台主机（地址可写成 "host" 或 "host:port"，默认端口 7777）。
    ///   • 收到 Welcome 后进入联机世界：<see cref="NetPlay.IsNetworkClient"/> = true → 关闭所有面板 → 加载 basic_world；
    ///     场景加载后 ClientService 把场景里的世界挂到这里（<see cref="AttachWorld"/>）；此后每个收到的快照
    ///     （WorldSnapshot.Parse → World.RestoreSnapshot）还原到本地世界——客户端不挂本地系统、不读写世界存档，纯表现。
    ///   • <see cref="SendAttack"/> / <see cref="SendPotion"/>：把玩家指令（左键攻击 / 右键喝药）发给服务器。
    ///   • <see cref="Leave"/>：断开连接，并关掉自己开的服务器。
    /// </summary>
    public sealed class NetService : MonoBehaviour
    {
        public static NetService Instance { get; private set; }

        private ClientService _client;
        private NetServer _server;      // 非空 = 本进程是主机（进程内权威服务器）
        private NetClient _connection;  // 非空 = 有一次联机会话（连接中 / 已连接 / 已进世界）
        private World _world;           // 进入联机世界后挂上的场景世界（只读表现用）
        private float _tickAccumulator;
        private bool _enteringWorld;    // 已发起「加载 basic_world」
        private bool _inNetWorld;       // 已进入并挂上联机世界
        private string _lastError = string.Empty;

        /// <summary>本进程是否为主机（开着 NetServer）。</summary>
        public bool IsHost => _server != null;

        /// <summary>是否有联机会话（连接中 / 已连接 / 已在联机世界）。</summary>
        public bool IsSessionActive => _connection != null;

        /// <summary>是否正在连接（还没收到 Welcome）。</summary>
        public bool IsConnecting => _connection != null && _connection.State == NetClientState.Connecting;

        /// <summary>是否已在联机世界里（场景世界已挂上、连接正常）。</summary>
        public bool IsInWorld => _inNetWorld && _world != null && _connection != null && _connection.State == NetClientState.Connected;

        /// <summary>服务器分配的玩家编号（从 1 开始；没连上时为 0）。</summary>
        public int PlayerId => _connection != null ? _connection.PlayerId : 0;

        /// <summary>最近一次失败的原因（中文，可直接展示）；成功开始 / Leave 后清空。</summary>
        public string LastError => _lastError;

        public bool HasError => !string.IsNullOrEmpty(_lastError);

        /// <summary>联机世界里由服务器快照还原的本地世界（没进世界时为 null）。</summary>
        public World ClientWorld => _world;

        /// <summary>自己的勇者实体（按 Welcome 里的实体 Id；没收到 Welcome 时为 Entity.Null）。</summary>
        public Entity OwnHeroEntity => _connection != null && _connection.IsWelcomed ? new Entity(_connection.HeroEntityId) : Entity.Null;

        private void Awake()
        {
            Instance = this;

            // 窗口失焦 / 最小化时 Unity 默认会停掉 Update（整个 tick 就跟着停了）——联机时主机或客户端一失焦就冻住，所以强制后台继续跑。
            // （ProjectSettings 的 Run In Background 也一并打开，编辑器 Play 与构建出来的客户端都生效）
            Application.runInBackground = true;
        }

        private void OnDestroy()
        {
            Leave();
            if (Instance == this)
                Instance = null;
        }

        /// <summary>由 ClientService 创建后注入宿主引用。</summary>
        public void Initialize(ClientService client)
        {
            _client = client;
        }

        // ---------------------------------------------------------------- 对外操作

        /// <summary>
        /// 创建主机：本进程启动权威服务器（TCP 监听 port）并把自己作为第一个玩家连上去（127.0.0.1）。
        /// 端口无法监听时返回 false，原因见 <see cref="LastError"/>。
        /// </summary>
        public bool StartHost(int port = NetProtocol.DefaultPort)
        {
            if (_connection != null)
                return false;

            _lastError = string.Empty;

            var server = new NetServer();
            if (!server.Start(port))
            {
                server.Dispose();
                _lastError = $"启动主机失败：端口 {port} 无法监听（可能已被占用）";
                return false;
            }

            _server = server;
            StartClient("127.0.0.1", server.Port);
            return true;
        }

        /// <summary>
        /// 加入主机：address 可以是 "127.0.0.1" 或 "192.168.1.10:7777"（不写端口用默认 7777）。
        /// 地址为空时返回 false（原因见 <see cref="LastError"/>）；连接结果在后续帧里由 Update 处理。
        /// </summary>
        public bool Join(string address, int defaultPort = NetProtocol.DefaultPort)
        {
            if (_connection != null)
                return false;

            _lastError = string.Empty;

            string host = address != null ? address.Trim() : string.Empty;
            int port = defaultPort;
            int colon = host.LastIndexOf(':');
            if (colon > 0 && int.TryParse(host.Substring(colon + 1), out int parsedPort) && parsedPort > 0 && parsedPort <= 65535)
            {
                host = host.Substring(0, colon).Trim();
                port = parsedPort;
            }

            if (string.IsNullOrEmpty(host))
            {
                _lastError = "请填写主机地址（例如 127.0.0.1）";
                return false;
            }

            StartClient(host, port);
            return true;
        }

        /// <summary>断开联机（同时关掉自己开的服务器）并清掉联机标记。</summary>
        public void Leave()
        {
            if (_connection != null)
            {
                _connection.Disconnect();
                _connection.Dispose();
                _connection = null;
            }
            StopServer();

            NetPlay.IsNetworkClient = false;
            _world = null;
            _enteringWorld = false;
            _inNetWorld = false;
            _tickAccumulator = 0f;
            _lastError = string.Empty;
        }

        /// <summary>发攻击指令（左键）。只在联机世界里有效。</summary>
        public void SendAttack()
        {
            SendCommand(PlayerCommandType.Attack);
        }

        /// <summary>发喝药指令（右键）。只在联机世界里有效。</summary>
        public void SendPotion()
        {
            SendCommand(PlayerCommandType.Potion);
        }

        /// <summary>进入联机世界场景后由 ClientService 调用：把场景里的 [ECS World] 的 World 挂上来（快照还原到它）。</summary>
        public void AttachWorld(EcsWorldBehaviour ecs)
        {
            _world = ecs != null ? ecs.World : null;
            _inNetWorld = _world != null;
            _enteringWorld = false;
        }

        // ---------------------------------------------------------------- 每帧驱动

        private void Update()
        {
            if (_server != null)
                TickServer();

            if (_connection == null)
                return;

            NetClientState state = _connection.State;

            if (state == NetClientState.Failed || state == NetClientState.Disconnected)
            {
                if (_enteringWorld || _inNetWorld)
                {
                    // 联机途中与主机断开：退出世界回主菜单
                    Debug.LogWarning("[NetService] 与主机的连接已断开：" + _connection.FailureReason);
                    Leave();
                    if (_client != null)
                        _client.ExitWorldToMainMenu();
                }
                else
                {
                    _lastError = string.IsNullOrEmpty(_connection.FailureReason) ? "连接已断开" : _connection.FailureReason;
                    _connection.Dispose();
                    _connection = null;
                    StopServer();
                }
                return;
            }

            if (state == NetClientState.Connected)
            {
                if (!_enteringWorld && !_inNetWorld)
                    BeginEnterWorld();

                if (_world != null && !_world.IsDisposed)
                    ApplyLatestSnapshot();
            }
        }

        private void TickServer()
        {
            const float dt = NetProtocol.TickSeconds;

            _tickAccumulator += Time.unscaledDeltaTime;

            int guard = 0;
            while (_tickAccumulator >= dt && guard < 4)
            {
                _server.Update(dt);
                _tickAccumulator -= dt;
                guard++;
            }

            // 长时间卡顿（比如切回窗口）之后不追帧，重新对齐
            if (_tickAccumulator > dt * 4f)
                _tickAccumulator = 0f;
        }

        private void BeginEnterWorld()
        {
            _enteringWorld = true;
            NetPlay.IsNetworkClient = true;

            if (_client != null && _client.UI != null)
                _client.UI.CloseAllPanels();

            SceneManager.LoadScene(SceneNames.BasicWorld);
        }

        private void ApplyLatestSnapshot()
        {
            if (!_connection.TryDequeueLatestSnapshot(out string text))
                return;

            WorldSnapshot snapshot = WorldSnapshot.Parse(text);
            _world.RestoreSnapshot(snapshot);
        }

        private void StartClient(string host, int port)
        {
            _enteringWorld = false;
            _inNetWorld = false;
            _world = null;

            var connection = new NetClient();
            _connection = connection;

            string playerName = "玩家";
            if (_client != null && _client.Profiles != null && _client.Profiles.SelectedProfile != null)
                playerName = _client.Profiles.SelectedProfile.Name;

            connection.Connect(host, port, playerName);
        }

        private void SendCommand(PlayerCommandType command)
        {
            if (_connection == null)
                return;
            if (!_enteringWorld && !_inNetWorld)
                return;

            _connection.SendCommand(command);
        }

        private void StopServer()
        {
            if (_server == null)
                return;

            _server.Dispose();
            _server = null;
        }
    }
}