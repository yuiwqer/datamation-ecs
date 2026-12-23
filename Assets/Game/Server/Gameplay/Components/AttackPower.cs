using System;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>攻击力（整数）。</summary>
    [Serializable]
    public struct AttackPower : IComponentData
    {
        /// <summary>组件名（ComponentRegistry 的注册 key）。</summary>
        public const string Key = "attack";

        public int Value;
    }
}
