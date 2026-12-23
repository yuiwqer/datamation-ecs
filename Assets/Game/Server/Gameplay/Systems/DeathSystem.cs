using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>死亡系统（order 300）：生命 Current <= 0 的实体发出 DeathEvent 并销毁（视图随之销毁）。</summary>
    public sealed class DeathSystem : SystemBase
    {
        /// <summary>系统名（SystemRegistry 的注册 key）。</summary>
        public const string Key = "death";

        public override void OnUpdate(float deltaTime)
        {
            // Query 返回值拷贝快照，循环中 DestroyEntity 是安全的
            foreach (var (entity, health) in World.Query<Health>())
            {
                if (health.Current > 0)
                    continue;

                World.TryGetComponent<Faction>(entity, out Faction faction);
                World.Events.Enqueue(new DeathEvent(entity, faction.Type));
                World.DestroyEntity(entity);
            }
        }
    }
}