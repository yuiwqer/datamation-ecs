namespace Game.Server.Gameplay
{
    /// <summary>玩家指令类型（客户端 → 服务器）：左键攻击 / 右键喝药。</summary>
    public enum PlayerCommandType : byte
    {
        /// <summary>攻击：冷却就绪时对目标出手（选目标规则见 <see cref="CombatRules.TrySelectPlayerTarget"/>）。</summary>
        Attack = 1,

        /// <summary>喝药：生命未满且有血药时回复 20 点（消耗 1 瓶）。</summary>
        Potion = 2,
    }
}