using System;
using System.Collections.Generic;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>
    /// 玩家指令系统（order 150）：结算服务器收到的玩家指令（左键攻击 / 右键喝药）。
    /// 指令由网络层在每 tick 的 World.Update 之前通过 <see cref="EnqueueCommand"/> 入队
    /// （不走 EventQueue：EventQueue 在 World.Update 帧首会被清空）。
    ///   • Attack：冷却就绪（Remaining ≤ epsilon）才出手，目标见 <see cref="CombatRules.TrySelectPlayerTarget"/>；
    ///     伤害 = max(1, 攻击力 - 目标防御力)，发 AttackEvent（同帧 KnockbackSystem 会据此击退），冷却重置为 Interval。
    ///     冷却没到 / 没有目标时忽略本次指令（不消耗冷却）。
    ///   • Potion：生命未满且有血药时回复 min(20, Max - Current)、血药 -1，发 HealEvent；满血 / 没药时忽略。
    /// 玩家实体的冷却倒计时仍由 AttackSystem 负责（它只跳过自动出手，不跳过冷却计时）。
    /// </summary>
    public sealed class PlayerCommandSystem : SystemBase
    {
        /// <summary>系统名（SystemRegistry 的注册 key）。</summary>
        public const string Key = "player.command";

        private const float CooldownEpsilon = 1e-5f;

        private struct QueuedCommand
        {
            public Entity Player;
            public PlayerCommandType Command;
        }

        private readonly List<QueuedCommand> _queued = new List<QueuedCommand>();
        private readonly List<QueuedCommand> _processing = new List<QueuedCommand>();

        /// <summary>把一条玩家指令入队，下一次 OnUpdate 时结算（由服务器 tick 在 World.Update 之前调用）。</summary>
        public void EnqueueCommand(Entity player, PlayerCommandType command)
        {
            _queued.Add(new QueuedCommand { Player = player, Command = command });
        }

        public override void OnUpdate(float deltaTime)
        {
            if (_queued.Count == 0)
                return;

            _processing.Clear();
            _processing.AddRange(_queued);
            _queued.Clear();

            for (int i = 0; i < _processing.Count; i++)
                Execute(_processing[i].Player, _processing[i].Command);

            _processing.Clear();
        }

        protected override void OnDestroy()
        {
            _queued.Clear();
            _processing.Clear();
        }

        private void Execute(Entity player, PlayerCommandType command)
        {
            if (!World.IsAlive(player))
                return;

            // 已死亡（生命 <= 0）的实体不再行动
            if (World.TryGetComponent<Health>(player, out Health health) && health.Current <= 0)
                return;

            switch (command)
            {
                case PlayerCommandType.Attack:
                    ExecuteAttack(player);
                    break;
                case PlayerCommandType.Potion:
                    ExecutePotion(player);
                    break;
            }
        }

        private void ExecuteAttack(Entity player)
        {
            if (!World.TryGetComponent<AttackPower>(player, out AttackPower attack))
                return;
            if (!World.TryGetComponent<AttackCooldown>(player, out AttackCooldown cooldown))
                return;

            // 冷却没到：忽略这次点击（不排队）
            if (cooldown.Remaining > CooldownEpsilon)
                return;

            if (!CombatRules.TrySelectPlayerTarget(World, player, out Entity target))
                return; // 没有目标：不出手、不消耗冷却

            if (World.TryGetComponent<Health>(target, out Health targetHealth))
            {
                int damage = CombatRules.CalculateDamage(World, attack.Value, target);
                targetHealth.Current -= damage;
                World.SetComponent(target, targetHealth);
                World.Events.Enqueue(new AttackEvent(player, target, damage, targetHealth.Current));
            }

            cooldown.Remaining = cooldown.Interval;
            World.SetComponent(player, cooldown);
        }

        private void ExecutePotion(Entity player)
        {
            if (!World.TryGetComponent<Health>(player, out Health health))
                return;
            if (!World.TryGetComponent<PotionBag>(player, out PotionBag potions))
                return;

            if (potions.Count <= 0)
                return;
            if (health.Max <= 0 || health.Current <= 0 || health.Current >= health.Max)
                return; // 满血不浪费血药

            int heal = Math.Min(HealthPotionSystem.HealAmount, health.Max - health.Current);
            if (heal <= 0)
                return;

            health.Current += heal;
            potions.Count -= 1;
            World.SetComponent(player, health);
            World.SetComponent(player, potions);
            World.Events.Enqueue(new HealEvent(player, heal, health.Current, potions.Count));
        }
    }
}