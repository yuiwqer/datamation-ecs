using System;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>生命值（整数）：Current <= 0 视为死亡（由 DeathSystem 处理）。</summary>
    [Serializable]
    public struct Health : IComponentData
    {
        /// <summary>组件名（ComponentRegistry 的注册 key）。</summary>
        public const string Key = "health";

        public int Current;
        public int Max;
    }
}
