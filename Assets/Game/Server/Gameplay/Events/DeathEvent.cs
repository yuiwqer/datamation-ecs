using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>实体死亡事件：死亡实体与它的阵营。</summary>
    public readonly struct DeathEvent
    {
        public readonly Entity Victim;
        public readonly FactionType Faction;

        public DeathEvent(Entity victim, FactionType faction)
        {
            Victim = victim;
            Faction = faction;
        }
    }
}