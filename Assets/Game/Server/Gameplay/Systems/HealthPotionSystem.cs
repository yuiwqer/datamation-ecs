using System;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>
    /// 血药系统（order 100）：拥有 Health + PotionBag 的存活实体，当生命严格低于 50% 时自动喝一瓶：
    /// 恢复 20 点（不超过上限）并消耗 1 瓶，发出 HealEvent。
    /// 带 <see cref="PlayerControl"/> 的玩家实体会被跳过（喝药改由玩家右键指令结算）。
    /// </summary>
    public sealed class HealthPotionSystem : SystemBase
    {
        /// <summary>系统名（SystemRegistry 的注册 key）。</summary>
        public const string Key = "healthpotion";

        public const int HealAmount = 20;
        public const float HealthPercentThreshold = 0.5f;

        public override void OnUpdate(float deltaTime)
        {
            foreach (var (entity, health, potions) in World.Query<Health, PotionBag>())
            {
                // 玩家主控实体不自动喝药（只认玩家的右键指令）
                if (World.HasComponent<PlayerControl>(entity))
                    continue;

                if (potions.Count <= 0)
                    continue;

                // 无效血量（Max <= 0）或已死亡不喝
                if (health.Max <= 0 || health.Current <= 0)
                    continue;

                // 严格小于 50% 才可用（恰好 50% 不可用）
                if (!((float)health.Current / health.Max < HealthPercentThreshold))
                    continue;

                int heal = Math.Min(HealAmount, health.Max - health.Current);
                if (heal <= 0)
                    continue;

                Health updatedHealth = health;
                PotionBag updatedPotions = potions;
                updatedHealth.Current += heal;
                updatedPotions.Count -= 1;
                World.SetComponent(entity, updatedHealth);
                World.SetComponent(entity, updatedPotions);
                World.Events.Enqueue(new HealEvent(entity, heal, updatedHealth.Current, updatedPotions.Count));
            }
        }
    }
}