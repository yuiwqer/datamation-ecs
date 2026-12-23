using System;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>
    /// 玩家主控标记：带这个组件的实体由「玩家指令」驱动攻击与喝药，不再走自动系统（AttackSystem / HealthPotionSystem 会跳过它）。
    /// PlayerId 由服务器分配（从 1 开始，按加入顺序递增）。组件名 "player"，随世界快照一起下发给客户端用于识别各玩家。
    /// </summary>
    [Serializable]
    public struct PlayerControl : IComponentData
    {
        /// <summary>组件名（ComponentRegistry 的注册 key）。</summary>
        public const string Key = "player";

        public int PlayerId;
    }
}