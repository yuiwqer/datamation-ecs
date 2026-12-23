using UnityEngine;

namespace Game.Server.Net
{
    /// <summary>
    /// 独立服务器入口（挂 <c>net_server.unity</c> 的 [Net Server] 对象上；用于 Server Build 无头服，也可在编辑器里直接打开该场景 Play 当主机）：
    /// Start 时创建并启动 <see cref="NetServer"/>（TCP 监听 + 权威世界，默认 7777 端口），
    /// Update 里用固定步长（30 Hz，<see cref="NetProtocol.TickSeconds"/>）驱动它——
    /// 用 <see cref="Time.unscaledDeltaTime"/> 累加，不受 timeScale 影响，卡顿后不追帧。
    /// 场景不需要相机、UI、ClientService；OnDestroy / OnApplicationQuit 时关闭服务器。
    /// 客户端（含联机 HUD）用主菜单「联机游戏」输入主机地址加入即可。
    /// </summary>
    public sealed class ServerBootstrap : MonoBehaviour
    {
        [Tooltip("TCP 监听端口（0 = 由系统分配临时端口；默认 7777）")]
        [SerializeField]
        private int _port = NetProtocol.DefaultPort;

        private NetServer _server;
        private float _accumulator;

        /// <summary>实际监听端口（启动后有效；启动失败为 0）。</summary>
        public int Port => _server != null ? _server.Port : 0;

        private void Start()
        {
            // 编辑器 Play 里当主机时，切到别的窗口就会失焦：不设这个的话 Update 会停，tick 就断了（无头服本来就是无窗口运行，不受影响）
            Application.runInBackground = true;

            var server = new NetServer();
            if (!server.Start(_port))
            {
                server.Dispose();
                Debug.LogError($"[ServerBootstrap] 权威服务器启动失败：端口 {_port} 无法监听（可能已被占用）");
                return;
            }

            _server = server;
            Debug.Log($"[ServerBootstrap] 权威服务器已启动：端口 {_server.Port}，tick {NetProtocol.TickRate} Hz（等待客户端加入）");
        }

        private void Update()
        {
            if (_server == null)
                return;

            const float dt = NetProtocol.TickSeconds;
            _accumulator += Time.unscaledDeltaTime;

            int guard = 0;
            while (_accumulator >= dt && guard < 4)
            {
                _server.Update(dt);
                _accumulator -= dt;
                guard++;
            }

            if (_accumulator > dt * 4f)
                _accumulator = 0f;
        }

        private void OnDestroy()
        {
            Shutdown();
        }

        private void OnApplicationQuit()
        {
            Shutdown();
        }

        private void Shutdown()
        {
            if (_server == null)
                return;

            _server.Dispose();
            _server = null;
        }
    }
}