using System;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>血药数量：生命低于 50% 时由 HealthPotionSystem 自动使用一瓶。</summary>
    [Serializable]
    public struct PotionBag : IComponentData
    {
        /// <summary>组件名（ComponentRegistry 的注册 key）。</summary>
        public const string Key = "potion";

        public int Count;
    }
}
