using System;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>攻击冷却：Interval 为两次攻击间隔（秒），Remaining 为距离下次可攻击剩余时间（秒）。</summary>
    [Serializable]
    public struct AttackCooldown : IComponentData
    {
        /// <summary>组件名（ComponentRegistry 的注册 key）。</summary>
        public const string Key = "attack.cooldown";

        public float Interval;
        public float Remaining;
    }
}
