using System;
using System.Collections.Generic;

namespace Game.Server.Core
{
    /// <summary>
    /// 组件编解码器：负责「组件名（字符串 key）↔ 值类型组件 ↔ JSON 字符串」的转换。
    /// 由 <see cref="ComponentRegistry"/> 注册和查找，World 读写组件时统一走它。
    /// </summary>
    public interface IComponentCodec
    {
        /// <summary>组件名（实体组件字典里的 key）。</summary>
        string Key { get; }

        /// <summary>组件对应的值类型。</summary>
        Type ComponentType { get; }

        /// <summary>值类型组件 → JSON 字符串（参数是装箱后的组件值）。</summary>
        string Encode(object component);

        /// <summary>JSON 字符串 → 值类型组件（装箱返回；JSON 非法时抛异常）。</summary>
        object Decode(string json);
    }

    /// <summary>
    /// 泛型组件编解码器：把编码 / 解码委托绑定到具体组件类型上。
    /// </summary>
    public sealed class ComponentCodec<T> : IComponentCodec where T : struct, IComponentData
    {
        private readonly Func<T, string> _encode;
        private readonly Func<string, T> _decode;

        public ComponentCodec(string key, Func<T, string> encode, Func<string, T> decode)
        {
            Key = key;
            _encode = encode ?? throw new ArgumentNullException(nameof(encode));
            _decode = decode ?? throw new ArgumentNullException(nameof(decode));
        }

        public string Key { get; }

        public Type ComponentType => typeof(T);

        public string Encode(object component)
        {
            return _encode((T)component);
        }

        public object Decode(string json)
        {
            return _decode(json);
        }
    }

    /// <summary>
    /// 组件注册表：维护「组件名（字符串）↔ 组件类型 ↔ 编解码器（JSON）」的双向查找。
    /// 实体上只存「组件名 → JSON 字符串」，World 的泛型读写接口先按组件类型查出 codec，再按 codec 的 Key 找到条目；
    /// 存档快照里也直接使用组件名作为字典 key。
    /// 默认 codec 用 <see cref="JsonComponentSerializer"/>（纯 C# 的轻量 JSON）把值类型组件序列化成 JSON 字符串；
    /// 需要特殊格式的组件可传自定义 encode / decode 委托注册。
    /// </summary>
    public sealed class ComponentRegistry
    {
        private readonly Dictionary<string, IComponentCodec> _byKey =
            new Dictionary<string, IComponentCodec>(StringComparer.Ordinal);

        private readonly Dictionary<Type, IComponentCodec> _byType = new Dictionary<Type, IComponentCodec>();

        /// <summary>已注册的组件数量。</summary>
        public int Count => _byType.Count;

        /// <summary>已注册的全部组件编解码器。</summary>
        public IEnumerable<IComponentCodec> Codecs => _byType.Values;

        /// <summary>
        /// 用默认 JSON codec（<see cref="JsonComponentSerializer"/>）注册一个组件。
        /// 同一组件类型 + 同一组件名重复注册会被忽略（幂等）；与已有注册冲突时抛异常。
        /// </summary>
        public void Register<T>(string key) where T : struct, IComponentData
        {
            Register<T>(key, component => JsonComponentSerializer.ToJson(component), json => JsonComponentSerializer.FromJson<T>(json));
        }

        /// <summary>用自定义编解码委托注册一个组件（例如特殊 JSON 结构或兼容旧格式）。</summary>
        public void Register<T>(string key, Func<T, string> encode, Func<string, T> decode) where T : struct, IComponentData
        {
            if (string.IsNullOrEmpty(key))
                throw new ArgumentException("组件名不能为空", nameof(key));
            ThrowIfInvalidPart(key, "组件名");
            if (encode == null)
                throw new ArgumentNullException(nameof(encode));
            if (decode == null)
                throw new ArgumentNullException(nameof(decode));

            if (_byKey.TryGetValue(key, out IComponentCodec existingByKey))
            {
                if (existingByKey.ComponentType == typeof(T))
                    return; // 同一组件同一组件名：重复注册直接忽略
                throw new InvalidOperationException($"组件名 {key} 已被 {existingByKey.ComponentType.Name} 占用，不能再分配给 {typeof(T).Name}");
            }

            if (_byType.TryGetValue(typeof(T), out IComponentCodec existingByType))
                throw new InvalidOperationException($"{typeof(T).Name} 已注册为组件名 {existingByType.Key}，不能再注册为 {key}");

            var codec = new ComponentCodec<T>(key, encode, decode);
            _byKey.Add(key, codec);
            _byType.Add(typeof(T), codec);
        }

        public bool IsRegistered<T>() where T : struct, IComponentData
        {
            return _byType.ContainsKey(typeof(T));
        }

        /// <summary>按组件名查 codec。</summary>
        public bool TryGetCodec(string key, out IComponentCodec codec)
        {
            if (string.IsNullOrEmpty(key))
            {
                codec = null;
                return false;
            }

            return _byKey.TryGetValue(key, out codec);
        }

        /// <summary>按组件类型查 codec。</summary>
        public bool TryGetCodec(Type componentType, out IComponentCodec codec)
        {
            if (componentType == null)
            {
                codec = null;
                return false;
            }

            return _byType.TryGetValue(componentType, out codec);
        }

        /// <summary>取某组件类型的组件名；未注册时抛异常。</summary>
        public string GetKey<T>() where T : struct, IComponentData
        {
            if (_byType.TryGetValue(typeof(T), out IComponentCodec codec))
                return codec.Key;

            throw new InvalidOperationException($"组件 {typeof(T).Name} 未在 ComponentRegistry 注册");
        }

        /// <summary>组件名 / 实体 Id 中不允许出现的字符（快照文本格式的分隔符）。</summary>
        internal static void ThrowIfInvalidPart(string text, string what)
        {
            if (text.IndexOf('|') >= 0 || text.IndexOf('=') >= 0 || text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0)
                throw new ArgumentException($"{what}不能包含 | = 换行 等分隔字符：{text}");
        }
    }
}