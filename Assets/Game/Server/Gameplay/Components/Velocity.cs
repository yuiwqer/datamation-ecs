using System;
using UnityEngine;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>速度（米/秒）；仅用于击退 / 击飞 / 重力的瞬时积分。</summary>
    [Serializable]
    public struct Velocity : IComponentData
    {
        /// <summary>组件名（ComponentRegistry 的注册 key）。</summary>
        public const string Key = "velocity";

        public Vector3 Value;
    }
}
