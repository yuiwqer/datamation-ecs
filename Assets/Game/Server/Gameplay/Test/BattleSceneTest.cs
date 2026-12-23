using System.Collections.Generic;
using Game.Server.Core;
using Game.Server.Net;
using UnityEngine;

namespace Game.Server.Gameplay.Test
{
    /// <summary>
    /// 世界场景入口（挂在 basic_world.unity 的 [ECS World] 上，与 EcsWorldBehaviour 同一对象）：
    /// Start 时注册系统管线（BattleScenario.AddSystems）→ 先订阅实体生命周期再创建初始勇者与哥布林；
    /// 实体创建时在 [ECS World] 下生成对应外观 GameObject（挂 EntityView，name = 实体 Id），
    /// 实体销毁（死亡）时销毁对应 GameObject。
    /// 联机客户端模式（<see cref="NetPlay.IsNetworkClient"/>）：世界是服务器的只读表现层——不挂本地系统、不建初始实体，
    /// 只注册组件（解码快照用）并订阅实体生命周期，实体由服务器快照还原（World.RestoreSnapshot）创建 / 销毁。
    /// </summary>
    public sealed class BattleSceneTest : MonoBehaviour
    {
        /// <summary>胶囊子物体抬到脚底位置的高度（预制体里胶囊中心在根原点，脚底坐标为 y = 0）。</summary>
        public const float CapsuleCenterY = 1f;

        [Header("实体外观预制体（Assets/Game/Asset/Prefab 下的 Hero / Geblin）")]
        [SerializeField]
        private GameObject _heroPrefab;

        [SerializeField]
        private GameObject _goblinPrefab;

        private EcsWorldBehaviour _ecs;
        private World _world;
        private readonly Dictionary<Entity, EntityView> _views = new Dictionary<Entity, EntityView>();

        private void Start()
        {
            _ecs = GetComponent<EcsWorldBehaviour>();
            if (_ecs == null || !_ecs.IsInitialized)
            {
                Debug.LogError("[BattleSceneTest] 需要和 EcsWorldBehaviour 挂在同一个 [ECS World] 对象上");
                return;
            }

            _world = _ecs.World;

            // 联机客户端：世界是只读表现层——不挂本地系统、不建初始实体，实体只由服务器快照还原（RestoreSnapshot）产生
            if (NetPlay.IsNetworkClient)
            {
                GameplayComponents.Register(_world.Registry);
                _world.EntityCreated += OnEntityCreated;
                _world.EntityDestroyed += OnEntityDestroyed;

                // 订阅之前可能已经有实体（快照比场景 Start 先到）：补建一次视图，避免漏掉 GameObject
                IReadOnlyList<Entity> existing = _world.GetAllEntities();
                for (int i = 0; i < existing.Count; i++)
                    OnEntityCreated(existing[i]);
                return;
            }

            // 1. 注册系统注册表并按默认系统名列表挂载管线（喝药 → 攻击 → 击退 → 移动 → 死亡）
            BattleScenario.AddSystems(_world);

            // 2. 必须先订阅实体生命周期，再创建实体（EntityCreated 是同步回调）
            _world.EntityCreated += OnEntityCreated;
            _world.EntityDestroyed += OnEntityDestroyed;

            // 3. 初始实体：勇者 + 哥布林
            BattleScenario.CreateHero(_world);
            BattleScenario.CreateGoblin(_world);
        }

        private void OnDestroy()
        {
            if (_world != null)
            {
                _world.EntityCreated -= OnEntityCreated;
                _world.EntityDestroyed -= OnEntityDestroyed;
                _world = null;
            }
            _views.Clear();
        }

        // ---------------------------------------------------------------- 实体 → 场景对象

        private void OnEntityCreated(Entity entity)
        {
            if (_views.ContainsKey(entity))
                return;

            GameObject prefab = ResolvePrefab(entity);
            GameObject instance;

            if (prefab != null)
            {
                instance = Instantiate(prefab, _ecs.EntityRoot, false);
                PlaceCapsuleOnFoot(instance);
            }
            else
            {
                instance = new GameObject();
                instance.transform.SetParent(_ecs.EntityRoot, false);
            }

            instance.name = entity.ToString();
            var view = instance.AddComponent<EntityView>();
            view.Bind(_world, entity);
            _views[entity] = view;
        }

        private void OnEntityDestroyed(Entity entity)
        {
            if (!_views.TryGetValue(entity, out EntityView view))
                return;

            _views.Remove(entity);
            if (view != null)
                Destroy(view.gameObject);
        }

        private GameObject ResolvePrefab(Entity entity)
        {
            if (!_world.TryGetComponent<ViewData>(entity, out ViewData viewData))
                return null;

            if (viewData.PrefabId == BattleScenario.HeroPrefabId)
                return _heroPrefab;

            if (viewData.PrefabId == BattleScenario.GoblinPrefabId)
                return _goblinPrefab;

            return null;
        }

        /// <summary>把预制体里的 Capsule 子物体抬到脚底坐标上方（胶囊中心 y = 1，胶囊才立在地面上）。</summary>
        private static void PlaceCapsuleOnFoot(GameObject instance)
        {
            Transform capsule = instance.transform.Find("Capsule");
            if (capsule == null)
                return;

            Vector3 local = capsule.localPosition;
            capsule.localPosition = new Vector3(local.x, CapsuleCenterY, local.z);
        }
    }
}