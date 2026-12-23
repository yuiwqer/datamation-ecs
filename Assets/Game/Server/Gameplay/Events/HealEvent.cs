using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>自动使用血药事件：使用者、实际恢复量、恢复后生命、剩余血药。</summary>
    public readonly struct HealEvent
    {
        public readonly Entity User;
        public readonly int Amount;
        public readonly int HealthAfter;
        public readonly int PotionsLeft;

        public HealEvent(Entity user, int amount, int healthAfter, int potionsLeft)
        {
            User = user;
            Amount = amount;
            HealthAfter = healthAfter;
            PotionsLeft = potionsLeft;
        }
    }
}