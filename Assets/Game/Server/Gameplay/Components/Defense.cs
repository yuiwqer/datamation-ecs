using System;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>防御力（整数）：受到的伤害 = max(1, 攻击力 - 防御力)。</summary>
    [Serializable]
    public struct Defense : IComponentData
    {
        /// <summary>组件名（ComponentRegistry 的注册 key）。</summary>
        public const string Key = "defense";

        public int Value;
    }
}
