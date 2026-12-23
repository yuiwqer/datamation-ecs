using System;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>
    /// 玩法系统在 <see cref="SystemRegistry"/> 上的注册入口：
    /// 每个系统把自己声明的系统名（<c>XxxSystem.Key</c>）、工厂与默认 order 注册到系统注册表；
    /// 世界按系统名列表挂载系统时从注册表新建实例（不同世界可挂不同列表）。幂等：重复注册直接忽略。
    /// </summary>
    public static class GameplaySystems
    {
        public static void Register(SystemRegistry registry)
        {
            if (registry == null)
                throw new ArgumentNullException(nameof(registry));

            registry.Register(HealthPotionSystem.Key, () => new HealthPotionSystem(), BattleScenario.OrderHealthPotion);
            registry.Register(PlayerCommandSystem.Key, () => new PlayerCommandSystem(), BattleScenario.OrderPlayerCommand);
            registry.Register(AttackSystem.Key, () => new AttackSystem(), BattleScenario.OrderAttack);
            registry.Register(KnockbackSystem.Key, () => new KnockbackSystem(), BattleScenario.OrderKnockback);
            registry.Register(MovementSystem.Key, () => new MovementSystem(), BattleScenario.OrderMovement);
            registry.Register(DeathSystem.Key, () => new DeathSystem(), BattleScenario.OrderDeath);
        }
    }
}