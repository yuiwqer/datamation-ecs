using UnityEngine;

namespace Game.Server.Core
{
    /// <summary>
    /// 挂在场景中的 [ECS World] 对象上：负责创建、每帧驱动并销毁 <see cref="Core.World"/>。
    /// 该对象同时作为实体对应 GameObject 的父节点（<see cref="EntityRoot"/>）。
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Game/ECS/ECS World Behaviour")]
    public sealed class EcsWorldBehaviour : MonoBehaviour
    {
        [Tooltip("切换场景时保留该对象与 World")]
        [SerializeField]
        private bool _dontDestroyOnLoad;

        private World _world;

        /// <summary>当前挂载的 ECS World；未初始化时为 null。</summary>
        public World World => _world;

        /// <summary>实体对应 GameObject 的父节点（本组件所在对象）。</summary>
        public Transform EntityRoot => transform;

        public bool IsInitialized => _world != null;

        private void Awake()
        {
            if (_world != null)
                return;

            _world = new World();

            if (_dontDestroyOnLoad)
                DontDestroyOnLoad(gameObject);
        }

        private void Update()
        {
            if (_world != null)
                _world.Update(Time.deltaTime);
        }

        private void OnDestroy()
        {
            if (_world == null)
                return;

            var world = _world;
            _world = null;
            world.Dispose();
        }
    }
}