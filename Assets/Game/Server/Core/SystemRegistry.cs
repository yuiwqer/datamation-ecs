using System;
using System.Collections.Generic;

namespace Game.Server.Core
{
    /// <summary>
    /// 系统注册表：维护「系统名（字符串）↔ 系统类型 + 工厂 + 默认 order」。
    /// 每个 World 自带一份；<see cref="World.AddSystem(string)"/> 按名字从注册表建出系统实例，
    /// 并按登记的 order 挂到那个 World 上——所以不同世界挂的系统可以不一样。
    /// 注册规则与 <see cref="ComponentRegistry"/> 一致：同名同类型重复注册忽略（幂等），冲突抛异常。
    /// </summary>
    public sealed class SystemRegistry
    {
        private sealed class SystemEntry
        {
            public readonly string Name;
            public readonly Func<SystemBase> Factory;
            public readonly Type SystemType;
            public readonly int Order;

            public SystemEntry(string name, Func<SystemBase> factory, Type systemType, int order)
            {
                Name = name;
                Factory = factory;
                SystemType = systemType;
                Order = order;
            }
        }

        private readonly Dictionary<string, SystemEntry> _byName =
            new Dictionary<string, SystemEntry>(StringComparer.Ordinal);

        private readonly Dictionary<Type, SystemEntry> _byType = new Dictionary<Type, SystemEntry>();

        private readonly List<string> _names = new List<string>();

        /// <summary>已注册的系统数量。</summary>
        public int Count => _byName.Count;

        /// <summary>已注册的系统名（按注册先后）。</summary>
        public IReadOnlyList<string> Names => _names;

        /// <summary>
        /// 注册一个系统：系统名 → 系统类型 + 工厂（每次按名挂载时调用工厂新建实例）+ 默认 order（升序执行）。
        /// 同一个名字 + 同一个系统类型重复注册会被忽略；与已有注册冲突时抛异常。
        /// </summary>
        public void Register<T>(string name, Func<T> factory, int order = 0) where T : SystemBase
        {
            if (string.IsNullOrEmpty(name))
                throw new ArgumentException("系统名不能为空", nameof(name));
            ComponentRegistry.ThrowIfInvalidPart(name, "系统名");
            if (factory == null)
                throw new ArgumentNullException(nameof(factory));

            Type systemType = typeof(T);

            if (_byName.TryGetValue(name, out SystemEntry existingByName))
            {
                if (existingByName.SystemType == systemType)
                    return; // 同名同系统：重复注册直接忽略
                throw new InvalidOperationException($"系统名 {name} 已被 {existingByName.SystemType.Name} 占用，不能再分配给 {systemType.Name}");
            }

            if (_byType.TryGetValue(systemType, out SystemEntry existingByType))
                throw new InvalidOperationException($"{systemType.Name} 已注册为系统名 {existingByType.Name}，不能再注册为 {name}");

            var entry = new SystemEntry(name, () => factory(), systemType, order);
            _byName.Add(name, entry);
            _byType.Add(systemType, entry);
            _names.Add(name);
        }

        /// <summary>用无参构造函数注册一个系统。</summary>
        public void Register<T>(string name, int order = 0) where T : SystemBase, new()
        {
            Register(name, () => new T(), order);
        }

        public bool IsRegistered(string name)
        {
            return !string.IsNullOrEmpty(name) && _byName.ContainsKey(name);
        }

        public bool IsRegistered<T>() where T : SystemBase
        {
            return _byType.ContainsKey(typeof(T));
        }

        /// <summary>按系统名查登记的 order；未注册时返回 false。</summary>
        public bool TryGetOrder(string name, out int order)
        {
            if (!string.IsNullOrEmpty(name) && _byName.TryGetValue(name, out SystemEntry entry))
            {
                order = entry.Order;
                return true;
            }

            order = 0;
            return false;
        }

        /// <summary>取某系统类型的系统名；未注册时返回 null。</summary>
        public string GetName<T>() where T : SystemBase
        {
            return _byType.TryGetValue(typeof(T), out SystemEntry entry) ? entry.Name : null;
        }

        /// <summary>
        /// 按系统名新建一个系统实例并带出登记的 order。建出的实例不会挂到任何 World，
        /// 由 <see cref="World.AddSystem(string)"/> 负责挂载；名字未注册时抛异常。
        /// </summary>
        public SystemBase Create(string name, out int order)
        {
            if (string.IsNullOrEmpty(name))
                throw new ArgumentException("系统名不能为空", nameof(name));

            if (!_byName.TryGetValue(name, out SystemEntry entry))
                throw new InvalidOperationException($"系统名 {name} 未在 SystemRegistry 注册");

            order = entry.Order;
            return entry.Factory();
        }
    }
}