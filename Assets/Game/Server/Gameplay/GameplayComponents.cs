using System;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>
    /// 玩法组件在 <see cref="ComponentRegistry"/> 上的注册入口：
    /// 每个组件把自己声明的组件名（<c>Xxx.Key</c>）注册到注册表，World 读写组件、存档快照都以组件名为 key。
    /// 幂等：重复调用不会重复注册（同名同类型忽略）。
    /// </summary>
    public static class GameplayComponents
    {
        public static void Register(ComponentRegistry registry)
        {
            if (registry == null)
                throw new ArgumentNullException(nameof(registry));

            registry.Register<Health>(Health.Key);
            registry.Register<AttackPower>(AttackPower.Key);
            registry.Register<Defense>(Defense.Key);
            registry.Register<PlayerControl>(PlayerControl.Key);
            registry.Register<PotionBag>(PotionBag.Key);
            registry.Register<Faction>(Faction.Key);
            registry.Register<AttackCooldown>(AttackCooldown.Key);
            registry.Register<Position>(Position.Key);
            registry.Register<Velocity>(Velocity.Key);
        }
    }
}