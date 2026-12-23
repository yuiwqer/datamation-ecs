using System;

namespace Game.Server.Core
{
    /// <summary>
    /// ECS 内核内建的视图描述组件（组件名 <see cref="Key"/> = "view"）。
    /// 在创建实体时提供，用于告诉表现层使用哪个预制体；为空字符串时表现层使用默认空 GameObject。
    /// </summary>
    [Serializable]
    public struct ViewData : IComponentData
    {
        /// <summary>组件名（ComponentRegistry 的注册 key）。</summary>
        public const string Key = "view";

        /// <summary>外观资源 id（预制体 key）。</summary>
        public string PrefabId;
    }
}