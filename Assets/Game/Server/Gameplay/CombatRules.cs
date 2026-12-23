using System;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>
    /// 战斗结算共用规则（选目标 / 算伤害）：自动出手的 <see cref="AttackSystem"/> 与玩家指令出手的
    /// <see cref="PlayerCommandSystem"/> 共用，保证两边的判定口径一致。
    /// </summary>
    public static class CombatRules
    {
        /// <summary>
        /// 选敌对目标：不在攻击者自身、敌对阵营、有 Health 且 Current &gt; 0，多个候选里取实体 Id 序数最小者。
        /// 找不到返回 false（target = Entity.Null）。
        /// </summary>
        public static bool TrySelectHostileTarget(World world, Entity attacker, FactionType attackerFaction, out Entity target)
        {
            target = Entity.Null;

            foreach (var (entity, faction) in world.Query<Faction>())
            {
                if (entity == attacker || faction.Type == attackerFaction)
                    continue;

                if (!world.TryGetComponent<Health>(entity, out Health health) || health.Current <= 0)
                    continue;

                if (target.IsNull || entity.CompareTo(target) < 0)
                    target = entity;
            }

            return !target.IsNull;
        }

        /// <summary>
        /// 玩家出手选目标：先按阵营（<see cref="TrySelectHostileTarget"/>，有敌对怪物时先打怪）；
        /// 没有敌对阵营目标时，取「另一个玩家主控且存活的实体」里 Id 序数最小者——两名玩家的勇者互为对手（PvP 回退规则）。
        /// 找不到返回 false。
        /// </summary>
        public static bool TrySelectPlayerTarget(World world, Entity attacker, out Entity target)
        {
            if (world.TryGetComponent<Faction>(attacker, out Faction faction) &&
                TrySelectHostileTarget(world, attacker, faction.Type, out target))
            {
                return true;
            }

            target = Entity.Null;
            foreach (var (entity, control) in world.Query<PlayerControl>())
            {
                if (entity == attacker)
                    continue;

                if (!world.TryGetComponent<Health>(entity, out Health health) || health.Current <= 0)
                    continue;

                if (target.IsNull || entity.CompareTo(target) < 0)
                    target = entity;
            }

            return !target.IsNull;
        }

        /// <summary>伤害 = max(1, 攻击力 - 目标防御力)；目标没有 Defense 组件时防御力按 0 算。</summary>
        public static int CalculateDamage(World world, int attackValue, Entity target)
        {
            int defense = world.TryGetComponent<Defense>(target, out Defense d) ? d.Value : 0;
            return Math.Max(1, attackValue - defense);
        }
    }
}