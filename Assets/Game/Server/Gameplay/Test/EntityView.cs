using Game.Server.Core;
using UnityEngine;

namespace Game.Server.Gameplay.Test
{
    /// <summary>
    /// 实体视图（挂在实体对应的 GameObject 上）：只读 ECS 的 Position 写入 transform.localPosition，
    /// 不回写 ECS；规则判定都在 Server 层系统里。
    /// </summary>
    public sealed class EntityView : MonoBehaviour
    {
        private World _world;
        private Entity _entity;

        public Entity Entity => _entity;

        /// <summary>绑定世界与实体，并立即同步一次位置。</summary>
        public void Bind(World world, Entity entity)
        {
            _world = world;
            _entity = entity;
            SyncPosition();
        }

        private void LateUpdate()
        {
            SyncPosition();
        }

        private void SyncPosition()
        {
            if (_world == null || _world.IsDisposed)
                return;

            if (_world.TryGetComponent<Position>(_entity, out Position position))
                transform.localPosition = position.Value;
        }
    }
}