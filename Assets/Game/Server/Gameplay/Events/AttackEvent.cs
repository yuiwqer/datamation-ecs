using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>一次攻击的结算事件：谁打了谁、伤害多少、目标剩余生命。</summary>
    public readonly struct AttackEvent
    {
        public readonly Entity Attacker;
        public readonly Entity Target;
        public readonly int Damage;
        public readonly int TargetHealthAfter;

        public AttackEvent(Entity attacker, Entity target, int damage, int targetHealthAfter)
        {
            Attacker = attacker;
            Target = target;
            Damage = damage;
            TargetHealthAfter = targetHealthAfter;
        }
    }
}