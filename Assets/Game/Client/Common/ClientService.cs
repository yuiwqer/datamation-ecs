using Game.Client.Service;
using Game.Client.View;
using Game.Server.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.Client.Common
{
    /// <summary>
    /// 客户端服务入口（ClientService，挂在场景的 [Game Bootstrap] 上）：
    /// 创建并初始化客户端服务（资产 / UI / 输入 / 玩家档案 / 世界存档），然后打开初始的 start_menu 页面。
    /// 服务节点作为 [Game Bootstrap] 的子物体创建；若场景里已经手动放了同名组件则直接复用。
    /// 跨场景不销毁（DontDestroyOnLoad）：切场景后整个服务树（含 Canvas / EventSystem）继续存在；
    /// 新场景里如果又挂了一个 ClientService，会直接销毁新来的那份，沿用已有实例。
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    public sealed class ClientService : MonoBehaviour
    {
        public static ClientService Instance { get; private set; }

        private AssetBundleService _assets;
        private UIService _ui;
        private InputService _input;
        private PlayerProfileService _profiles;
        private WorldSaveService _saves;
        private NetService _net;

        public AssetBundleService Assets => _assets;

        public UIService UI => _ui;

        public InputService Input => _input;

        public PlayerProfileService Profiles => _profiles;

        public WorldSaveService WorldSaves => _saves;

        /// <summary>联机服务（客户端 + 进程内主机，联机面板 / HUD 通过它连接、发指令）。</summary>
        public NetService Net => _net;

        private void Awake()
        {
            // 跨场景保留：已有实例时，新场景里的那份直接销毁（沿用旧实例，避免重复服务 / 重复 Canvas）
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;

            // 整个 [Game Bootstrap] 根节点及其子物体（三个服务、Canvas、EventSystem）切换到新场景时不销毁
            DontDestroyOnLoad(transform.root.gameObject);

            // 玩家档案作为客户端服务节点创建 / 复用（与资产、UI、输入服务同级），跨场景保留
            _profiles = GetOrCreateService<PlayerProfileService>("PlayerProfileService");
            _profiles.Initialize();
            // 世界存档同样作为客户端服务节点创建 / 复用，跨场景保留
            _saves = GetOrCreateService<WorldSaveService>("WorldSaveService");
            _saves.Initialize();

            // 游戏对象层级：
            // [Game Bootstrap]
            //   ├─ PlayerProfileService
            //   ├─ WorldSaveService
            //   ├─ AssetBundleService
            //   ├─ UIService ── Canvas / EventSystem
            //   ├─ InputService
            //   └─ NetService
            _assets = GetOrCreateService<AssetBundleService>("AssetBundleService");
            _ui = GetOrCreateService<UIService>("UIService");
            _input = GetOrCreateService<InputService>("InputService");
            _net = GetOrCreateService<NetService>("NetService");

            // 初始化顺序：资产 → UI → 输入（InputService 依赖 UIService 的页面栈与 AB 提供的 InputAction）
            _assets.Initialize();
            _ui.Initialize(_assets, _profiles, _saves);
            _input.Initialize(_assets, _ui);
            _net.Initialize(this);

            // 初始 Panel：start_menu（打开后 InputService 自动切到 start_menu Map）
            _ui.OpenPanel<StartMenuView>(StartMenuView.PanelKey);

            // 切场景后：进入世界场景 basic_world 时自动挂上世界状态读写桥（读档 / 自动存档）
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Update()
        {
            if (_ui == null || _input == null)
                return;

            // gameplay 输入可用时（没有 Panel 打开、当前 Map 是 gameplay）：Esc / 手柄 Start 弹出暂停菜单
            if (_ui.CurrentInputMap == InputMapNames.Gameplay &&
                _input.WasPressedThisFrame(InputActionNames.Cancel))
            {
                _ui.OpenPanel<PauseView>(PauseView.PanelKey);
            }
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;

            if (Instance == this)
                Instance = null;
        }

        /// <summary>
        /// 退出当前世界，回到初始场景（主菜单 SampleScene）：
        ///  1. 联机会话时先断开联机（自己是主机则同时关掉服务器）；否则让 WorldSaveBridge 立即把当前世界状态存一次（不等下一次自动存档）；
        ///  2. 关掉全部 Panel（暂停菜单 OnClose 会把 Time.timeScale 恢复）；
        ///  3. 加载 SampleScene；场景加载完成后 OnSceneLoaded 会重新打开 start_menu。
        /// </summary>
        public void ExitWorldToMainMenu()
        {
            if (_net != null && _net.IsSessionActive)
            {
                _net.Leave();
            }
            else
            {
                WorldSaveBridge bridge = FindObjectOfType<WorldSaveBridge>();
                if (bridge != null)
                    bridge.SaveState();
            }

            if (_ui != null)
                _ui.CloseAllPanels();

            SceneManager.LoadScene(SceneNames.SampleScene);
        }

        /// <summary>
        /// 场景加载完成（此时场景里的 Awake/OnEnable 已跑完，Start 尚未执行）时：
        ///   • 进入世界场景 basic_world：在它的 [ECS World]（挂着 EcsWorldBehaviour 的节点）上加 WorldSaveBridge，
        ///     把选中世界存档里存的 ECS 状态读出来还原战场，并在游戏过程中定时写回去；
        ///   • 回到初始场景 SampleScene：重新打开 start_menu（若尚未打开）。
        /// </summary>
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == SceneNames.SampleScene)
            {
                if (_ui != null && !_ui.IsPanelOpen<StartMenuView>())
                {
                    _ui.CloseAllPanels();
                    _ui.OpenPanel<StartMenuView>(StartMenuView.PanelKey);
                }
                return;
            }

            if (scene.name != SceneNames.BasicWorld)
                return;

            GameObject[] roots = scene.GetRootGameObjects();
            EcsWorldBehaviour ecs = null;
            for (int i = 0; i < roots.Length && ecs == null; i++)
                ecs = roots[i].GetComponentInChildren<EcsWorldBehaviour>(true);

            if (ecs == null)
            {
                Debug.LogWarning("[ClientService] basic_world 里没有找到 [ECS World]（EcsWorldBehaviour），跳过世界存档读 / 写");
                return;
            }

            // 联机世界：世界内容全部来自服务器快照（不挂 WorldSaveBridge、不读写世界存档）——把世界挂给 NetService 并打开联机 HUD（GameView）
            if (_net != null && _net.IsSessionActive)
            {
                _net.AttachWorld(ecs);
                if (_ui != null && !_ui.IsPanelOpen<GameView>())
                    _ui.OpenPanel<GameView>(GameView.PanelKey);
                return;
            }

            if (ecs.GetComponent<WorldSaveBridge>() == null)
                ecs.gameObject.AddComponent<WorldSaveBridge>();
        }

        private T GetOrCreateService<T>(string nodeName) where T : MonoBehaviour
        {
            T service = GetComponentInChildren<T>(true);
            if (service != null)
                return service;

            var node = new GameObject(nodeName);
            node.transform.SetParent(transform, false);
            return node.AddComponent<T>();
        }
    }
}