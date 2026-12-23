using System;
using UnityEngine;
using Game.Server.Core;

namespace Game.Server.Gameplay
{
    /// <summary>逻辑位置（脚底坐标，[ECS World] 局部坐标，y = 0 为地面）。</summary>
    [Serializable]
    public struct Position : IComponentData
    {
        /// <summary>组件名（ComponentRegistry 的注册 key）。</summary>
        public const string Key = "position";

        public Vector3 Value;
    }
}
