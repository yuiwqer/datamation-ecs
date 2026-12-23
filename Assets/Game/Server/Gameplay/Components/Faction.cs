using System;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>阵营：同阵营不互相攻击。</summary>
    public enum FactionType
    {
        Hero = 0,
        Monster = 1,
    }

    /// <summary>实体所属阵营。</summary>
    [Serializable]
    public struct Faction : IComponentData
    {
        /// <summary>组件名（ComponentRegistry 的注册 key）。</summary>
        public const string Key = "faction";

        public FactionType Type;
    }
}
