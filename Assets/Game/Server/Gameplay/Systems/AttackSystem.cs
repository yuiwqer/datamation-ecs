using System;
using System.Collections.Generic;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>
    /// 攻击系统（order 200）：对拥有 AttackPower + AttackCooldown 的存活实体按冷却结算攻击。
    /// 冷却没到就只扣 Remaining；冷却到了选目标（敌对阵营、存活且 Id 序数最小），造成
    /// max(1, 攻击力 - 目标防御力) 的伤害并发出 AttackEvent，然后把 Remaining 重置为 Interval。
    /// 带 <see cref="PlayerControl"/> 的玩家实体会被跳过：这里只替它扣冷却，出手由玩家指令经
    /// <see cref="PlayerCommandSystem"/> 结算。
    /// </summary>
    public sealed class AttackSystem : SystemBase
    {
        /// <summary>系统名（SystemRegistry 的注册 key）。</summary>
        public const string Key = "attack";

        private const float CooldownEpsilon = 1e-5f;

        public override void OnUpdate(float deltaTime)
        {
            // Query 返回的是值拷贝快照：先按实体 Id 升序排好，保证同帧结算顺序确定
            var attackers = new List<(Entity entity, AttackPower attack, AttackCooldown cooldown)>(
                World.Query<AttackPower, AttackCooldown>());
            attackers.Sort((a, b) => a.entity.CompareTo(b.entity));

            foreach (var (entity, attack, cooldownValue) in attackers)
            {
                if (!World.IsAlive(entity))
                    continue;

                // 已死亡（生命 <= 0）的实体不再攻击
                if (World.TryGetComponent<Health>(entity, out Health health) && health.Current <= 0)
                    continue;

                AttackCooldown cooldown = cooldownValue;
                cooldown.Remaining -= deltaTime;

                // 玩家主控实体：只走冷却倒计时，不自动出手（攻击由 PlayerCommandSystem 按玩家点击结算）
                if (World.HasComponent<PlayerControl>(entity))
                {
                    cooldown.Remaining = Math.Max(0f, cooldown.Remaining);
                    World.SetComponent(entity, cooldown);
                    continue;
                }

                if (!World.TryGetComponent<Faction>(entity, out Faction faction))
                    continue;

                if (cooldown.Remaining > CooldownEpsilon)
                {
                    World.SetComponent(entity, cooldown);
                    continue;
                }

                if (!CombatRules.TrySelectHostileTarget(World, entity, faction.Type, out Entity target))
                {
                    // 没有目标：冷却停在 0，有目标的下帧立刻出手
                    cooldown.Remaining = 0f;
                    World.SetComponent(entity, cooldown);
                    continue;
                }

                if (World.TryGetComponent<Health>(target, out Health targetHealth))
                {
                    int damage = CombatRules.CalculateDamage(World, attack.Value, target);
                    targetHealth.Current -= damage;
                    World.SetComponent(target, targetHealth);
                    World.Events.Enqueue(new AttackEvent(entity, target, damage, targetHealth.Current));
                }

                cooldown.Remaining = cooldown.Interval;
                World.SetComponent(entity, cooldown);
            }
        }
    }
}