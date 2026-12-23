namespace Game.Server.Core
{
    /// <summary>
    /// 组件数据标记接口。所有组件均以 <c>struct</c> 实现，只放数据，不放逻辑与生命周期方法。
    /// 组件在实体上以「组件名（<see cref="ComponentRegistry"/> 注册的字符串 key）→ JSON 字符串」存放，
    /// 读写时经 <see cref="ComponentRegistry"/> 找到对应 codec 在值类型组件与 JSON 之间转换。
    /// </summary>
    public interface IComponentData
    {
    }
}