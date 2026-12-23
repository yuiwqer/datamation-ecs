using Game.Client.Service;
using Game.Server.Core;
using UnityEngine;

namespace Game.Client.Common
{
    /// <summary>
    /// 世界状态读写桥：把当前世界存档（WorldSave）的 ECS 状态与场景里的 World 接上。
    /// 由 <see cref="ClientService"/> 在 <c>basic_world</c> 场景加载后自动挂到 [ECS World]（与 EcsWorldBehaviour 同对象）上。
    ///
    /// 数据化 ECS 下整个世界就是一份数据（实体 GUID → 组件名 → JSON），所以读 / 存档就是对 World 整份快照：
    ///   • 读档（Start，排在 BattleSceneTest 创建实体之后）：若当前世界存档里有状态文本（WorldSave.StateData），
    ///     用 <see cref="World.RestoreSnapshot"/> 整体还原世界——快照里没有的实体销毁、缺失的实体按原 GUID 重建
    ///     （场景表现层收到 EntityCreated 后按 ViewData 重建 GameObject）、已有实体组件整体覆盖；
    ///     状态为空（新存档）时保持初始战场不动。
    ///   • 存档（每 <see cref="_autoSaveInterval"/> 秒，及退出 / 销毁时）：<see cref="World.CaptureSnapshot"/> → 快照文本
    ///     → 写回该世界存档（WorldSaveService.SetStateData，内部持久化）；文本没变时不写。
    ///
    /// 没有 ClientService 或没有选中世界存档（例如直接打开 basic_world 试玩）时什么都不做。
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class WorldSaveBridge : MonoBehaviour
    {
        [Tooltip("自动存档间隔（秒，不受 timeScale 影响）")]
        [SerializeField]
        private float _autoSaveInterval = 1f;

        private World _world;
        private WorldSaveService _saves;
        private string _saveId;
        private string _lastSavedText;
        private float _timer;
        private bool _ready;

        private void Start()
        {
            var ecs = GetComponent<EcsWorldBehaviour>();
            if (ecs == null || !ecs.IsInitialized)
            {
                Debug.LogWarning("[WorldSaveBridge] 需要与 EcsWorldBehaviour 挂在同一个对象上");
                return;
            }

            _world = ecs.World;

            ClientService client = ClientService.Instance;
            _saves = client != null ? client.WorldSaves : null;
            WorldSave save = _saves != null ? _saves.SelectedSave : null;
            if (save == null)
                return; // 没有 ClientService 或没选中世界存档：直接试玩，不读不写

            _saveId = save.Id;
            _ready = true;
            LoadState(save);
        }

        private void Update()
        {
            if (!_ready || _world == null || _world.IsDisposed)
                return;

            // 间隔 <= 0 时按默认 1 秒算（只在退出 / 销毁时存的话把间隔设大即可）
            float interval = _autoSaveInterval > 0f ? _autoSaveInterval : 1f;

            _timer += Time.unscaledDeltaTime;
            if (_timer < interval)
                return;

            _timer = 0f;
            SaveState();
        }

        private void OnApplicationQuit()
        {
            SaveState();
        }

        private void OnDestroy()
        {
            // 若 EcsWorldBehaviour 已先把 World 销毁，SaveState 会因 IsDisposed 安全返回
            SaveState();
            _ready = false;
            _world = null;
        }

        // ---------------------------------------------------------------- 读档

        private void LoadState(WorldSave save)
        {
            string text = save.StateData;
            if (string.IsNullOrEmpty(text))
                return; // 新存档：没有历史状态，保持初始战场

            WorldSnapshot snapshot = WorldSnapshot.Parse(text);
            if (snapshot.Count == 0)
            {
                Debug.LogWarning("[WorldSaveBridge] 世界存档里的状态文本无法解析（或为旧格式），按新开档处理");
                return;
            }

            // 整世界还原：上次已死亡的实体（快照里没有）被移除，快照里的实体按原 GUID 存在或重建，组件整体覆盖
            WorldRestoreResult result = _world.RestoreSnapshot(snapshot);
            _lastSavedText = text;
            Debug.Log($"[WorldSaveBridge] 已读取世界存档「{save.Name}」：{result}");
        }

        // ---------------------------------------------------------------- 存档

        /// <summary>
        /// 把当前世界编码成状态文本写回世界存档（文本与上次相同则不写）。返回是否真的写入了。
        /// </summary>
        public bool SaveState()
        {
            if (!_ready || _world == null || _world.IsDisposed)
                return false;

            string text = _world.CaptureSnapshot().ToText();
            if (text == _lastSavedText)
                return false;

            if (!_saves.SetStateData(_saveId, text))
                return false;

            _lastSavedText = text;
            return true;
        }
    }
}