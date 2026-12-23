using System;
using System.Collections.Generic;

namespace Game.Server.Core
{
    /// <summary>
    /// 数据化 ECS 世界容器：整个世界的状态就是一份纯数据——
    /// 每个实体（Id 为 GUID 字符串）持有一本「组件名 → JSON 字符串」字典；
    /// 组件名通过 <see cref="ComponentRegistry"/> 查找对应的值类型组件与 JSON 编解码器。
    /// 同时持有系统管线与事件队列，并负责实体生命周期回调（供场景桥接使用）。
    /// </summary>
    public sealed class World : IDisposable
    {
        /// <summary>单个实体的数据：组件名（ComponentRegistry 注册的 key）→ JSON 字符串。</summary>
        private sealed class EntityData
        {
            public readonly Dictionary<string, string> Components =
                new Dictionary<string, string>(StringComparer.Ordinal);
        }

        private readonly Dictionary<string, EntityData> _entities =
            new Dictionary<string, EntityData>(StringComparer.Ordinal);

        private readonly List<SystemRegistration> _systems = new List<SystemRegistration>();
        private int _nextSystemSequence;
        private bool _disposed;

        /// <summary>该世界使用的组件注册表（组件名 ↔ 组件类型 ↔ 编解码器）。</summary>
        public ComponentRegistry Registry { get; }

        /// <summary>
        /// 该世界的系统注册表（系统名 ↔ 系统类型 + 工厂 + 默认 order）。
        /// 用 <see cref="AddSystem(string)"/> / <see cref="AddSystems(IEnumerable{string})"/> 按名字挂系统时在这里查找。
        /// </summary>
        public SystemRegistry SystemRegistry { get; }

        public EventQueue Events { get; } = new EventQueue();

        public int EntityCount => _entities.Count;

        public int SystemCount => _systems.Count;

        public bool IsDisposed => _disposed;

        /// <summary>实体创建成功后的同步回调（此时实体已存活，且创建时写入的组件已就绪）。</summary>
        public event Action<Entity> EntityCreated;

        /// <summary>实体销毁时的同步回调（此时实体已标记为不存活，组件字典已移除）。</summary>
        public event Action<Entity> EntityDestroyed;

        public World() : this(new ComponentRegistry())
        {
        }

        /// <summary>用指定注册表创建世界；内建组件 <see cref="ViewData"/>（组件名 "view"）会自动注册。</summary>
        public World(ComponentRegistry registry)
        {
            Registry = registry ?? throw new ArgumentNullException(nameof(registry));
            Registry.Register<ViewData>(ViewData.Key);
            SystemRegistry = new SystemRegistry();
        }

        // ------------------------------------------------------------
        // 实体生命周期
        // ------------------------------------------------------------

        /// <summary>
        /// 创建实体：Id 是新生成的 GUID 字符串（32 位十六进制）。
        /// 若 <paramref name="view"/>.PrefabId 非空，会同时写入 <see cref="ViewData"/> 组件。
        /// </summary>
        public Entity CreateEntity(ViewData view = default)
        {
            ThrowIfDisposed();

            Entity entity = new Entity(NewEntityId());
            _entities.Add(entity.Id, new EntityData());

            if (!string.IsNullOrEmpty(view.PrefabId))
                SetComponent(entity, view);

            EntityCreated?.Invoke(entity);
            return entity;
        }

        /// <summary>销毁实体。不存活或重复销毁时直接返回（幂等）。</summary>
        public void DestroyEntity(Entity entity)
        {
            if (entity.IsNull || !_entities.Remove(entity.Id))
                return;

            EntityDestroyed?.Invoke(entity);
        }

        public bool IsAlive(Entity entity)
        {
            return !entity.IsNull && _entities.ContainsKey(entity.Id);
        }

        /// <summary>所有存活实体的快照（按 Id 序数升序）。</summary>
        public IReadOnlyList<Entity> GetAllEntities()
        {
            ThrowIfDisposed();

            if (_entities.Count == 0)
                return Array.Empty<Entity>();

            var result = new List<Entity>(_entities.Count);
            foreach (string id in SortedEntityIds())
                result.Add(new Entity(id));
            return result;
        }

        // ------------------------------------------------------------
        // 组件读写（泛型接口：按组件类型在 ComponentRegistry 里查组件名与 codec）
        // ------------------------------------------------------------

        public bool HasComponent<T>(Entity entity) where T : struct, IComponentData
        {
            if (!IsAlive(entity))
                return false;

            if (!Registry.TryGetCodec(typeof(T), out IComponentCodec codec))
                return false;

            return _entities[entity.Id].Components.ContainsKey(codec.Key);
        }

        public bool TryGetComponent<T>(Entity entity, out T value) where T : struct, IComponentData
        {
            value = default;

            if (!IsAlive(entity))
                return false;

            if (!Registry.TryGetCodec(typeof(T), out IComponentCodec codec))
                return false;

            if (!_entities[entity.Id].Components.TryGetValue(codec.Key, out string json))
                return false;

            try
            {
                value = (T)codec.Decode(json);
                return true;
            }
            catch (Exception)
            {
                // JSON 解析失败：按「没有该组件」处理，不让坏数据打断整个世界的运行
                value = default;
                return false;
            }
        }

        public T GetComponent<T>(Entity entity) where T : struct, IComponentData
        {
            if (TryGetComponent(entity, out T value))
                return value;

            throw new InvalidOperationException(
                $"实体 {entity.Id} 上不存在组件 {typeof(T).Name}（或实体已销毁 / 组件未在 ComponentRegistry 注册）");
        }

        /// <summary>写入组件：把值类型组件经 codec 编码成 JSON 字符串存进实体的组件字典（已存在则覆盖）。</summary>
        public void SetComponent<T>(Entity entity, T value) where T : struct, IComponentData
        {
            ThrowIfDisposed();

            if (!IsAlive(entity))
                throw new InvalidOperationException($"无法为不存在的实体 {entity.Id} 写入组件 {typeof(T).Name}");

            if (!Registry.TryGetCodec(typeof(T), out IComponentCodec codec))
                throw new InvalidOperationException($"组件 {typeof(T).Name} 未在 ComponentRegistry 注册");

            _entities[entity.Id].Components[codec.Key] = codec.Encode(value);
        }

        /// <summary>移除组件。实体不存活或没有该组件时返回 false。</summary>
        public bool RemoveComponent<T>(Entity entity) where T : struct, IComponentData
        {
            if (!IsAlive(entity))
                return false;

            if (!Registry.TryGetCodec(typeof(T), out IComponentCodec codec))
                return false;

            return _entities[entity.Id].Components.Remove(codec.Key);
        }

        // ------------------------------------------------------------
        // 组件读写（字符串接口：直接按组件名操作 JSON 字符串，数据层调试 / 工具用）
        // ------------------------------------------------------------

        public bool HasComponent(Entity entity, string componentKey)
        {
            if (!IsAlive(entity) || string.IsNullOrEmpty(componentKey))
                return false;

            return _entities[entity.Id].Components.ContainsKey(componentKey);
        }

        public bool TryGetComponentJson(Entity entity, string componentKey, out string json)
        {
            json = null;
            if (!IsAlive(entity) || string.IsNullOrEmpty(componentKey))
                return false;

            return _entities[entity.Id].Components.TryGetValue(componentKey, out json);
        }

        public void SetComponentJson(Entity entity, string componentKey, string json)
        {
            ThrowIfDisposed();

            if (!IsAlive(entity))
                throw new InvalidOperationException($"无法为不存在的实体 {entity.Id} 写入组件 {componentKey}");

            if (string.IsNullOrEmpty(componentKey))
                throw new ArgumentException("组件名不能为空", nameof(componentKey));

            _entities[entity.Id].Components[componentKey] = json ?? string.Empty;
        }

        public bool RemoveComponent(Entity entity, string componentKey)
        {
            if (!IsAlive(entity) || string.IsNullOrEmpty(componentKey))
                return false;

            return _entities[entity.Id].Components.Remove(componentKey);
        }

        // ------------------------------------------------------------
        // 查询（返回值快照，组件为值拷贝；修改后需 SetComponent 写回）
        // ------------------------------------------------------------

        public IReadOnlyList<(Entity entity, T component)> Query<T>() where T : struct, IComponentData
        {
            ThrowIfDisposed();

            if (!Registry.TryGetCodec(typeof(T), out _))
                return Array.Empty<(Entity, T)>();

            List<string> ids = SortedEntityIds();
            if (ids.Count == 0)
                return Array.Empty<(Entity, T)>();

            var result = new List<(Entity entity, T component)>(ids.Count);
            for (int i = 0; i < ids.Count; i++)
            {
                var entity = new Entity(ids[i]);
                if (TryGetComponent(entity, out T value))
                    result.Add((entity, value));
            }

            return result;
        }

        public IReadOnlyList<(Entity entity, T1 c1, T2 c2)> Query<T1, T2>()
            where T1 : struct, IComponentData
            where T2 : struct, IComponentData
        {
            ThrowIfDisposed();

            if (!Registry.TryGetCodec(typeof(T1), out _) ||
                !Registry.TryGetCodec(typeof(T2), out _))
            {
                return Array.Empty<(Entity, T1, T2)>();
            }

            List<string> ids = SortedEntityIds();
            if (ids.Count == 0)
                return Array.Empty<(Entity, T1, T2)>();

            var result = new List<(Entity entity, T1 c1, T2 c2)>(ids.Count);
            for (int i = 0; i < ids.Count; i++)
            {
                var entity = new Entity(ids[i]);
                if (TryGetComponent(entity, out T1 c1) && TryGetComponent(entity, out T2 c2))
                    result.Add((entity, c1, c2));
            }

            return result;
        }

        // ------------------------------------------------------------
        // 世界快照（整世界数据化保存 / 还原）
        // ------------------------------------------------------------

        /// <summary>把当前世界所有存活的实体及其组件拷贝成一份快照（实体按 Id 升序）。</summary>
        public WorldSnapshot CaptureSnapshot()
        {
            ThrowIfDisposed();

            var snapshot = new WorldSnapshot();
            foreach (string id in SortedEntityIds())
            {
                var copy = new Dictionary<string, string>(_entities[id].Components, StringComparer.Ordinal);
                snapshot.Set(id, copy);
            }

            return snapshot;
        }

        /// <summary>
        /// 用快照整体还原世界状态（快照是世界某一刻的完整数据，以它为准）：
        ///   1. 世界里存在、快照里没有的实体 → 销毁（例如上次已死亡的实体）；
        ///   2. 快照里有、世界里没有的实体 → 按原 GUID 新建，写入快照里的全部组件，再触发 <see cref="EntityCreated"/>
        ///      （场景表现层据此按 <see cref="ViewData"/> 重建 GameObject）；
        ///   3. 世界里已有的实体 → 组件字典整体替换为快照数据。
        /// 组件数据按原样写入（组件名不认识的条目也保留，交由后续版本处理）。
        /// </summary>
        public WorldRestoreResult RestoreSnapshot(WorldSnapshot snapshot)
        {
            ThrowIfDisposed();

            if (snapshot == null)
                throw new ArgumentNullException(nameof(snapshot));

            int removed = 0;
            int created = 0;
            int updated = 0;

            // 1. 快照里没有的实体：销毁
            if (_entities.Count > 0)
            {
                List<string> aliveIds = SortedEntityIds();
                for (int i = 0; i < aliveIds.Count; i++)
                {
                    if (snapshot.Contains(aliveIds[i]))
                        continue;

                    DestroyEntity(new Entity(aliveIds[i]));
                    removed++;
                }
            }

            // 2. 快照里的实体（按 Id 升序）
            foreach (string id in snapshot.EntityIds)
            {
                snapshot.TryGet(id, out Dictionary<string, string> components);

                if (_entities.TryGetValue(id, out EntityData existing))
                {
                    existing.Components.Clear();
                    CopyComponents(components, existing.Components);
                    updated++;
                    continue;
                }

                var data = new EntityData();
                CopyComponents(components, data.Components);
                _entities.Add(id, data);
                created++;
                EntityCreated?.Invoke(new Entity(id));
            }

            return new WorldRestoreResult(snapshot.Count, created, updated, removed);
        }

        // ------------------------------------------------------------
        // 系统管线与驱动
        // ------------------------------------------------------------

        /// <summary>添加系统实例（不经过系统注册表，该条目没有系统名）。order 升序执行，order 相同按添加顺序执行。</summary>
        public void AddSystem(SystemBase system, int order = 0)
        {
            if (system == null)
                throw new ArgumentNullException(nameof(system));

            AddSystemCore(system, order, null);
        }

        /// <summary>
        /// 按系统名挂载：从本世界的 <see cref="SystemRegistry"/> 查到系统类型 / 工厂 / order，新建实例并加入管线。
        /// 名字未注册或同名系统已挂在当前世界时抛异常。
        /// </summary>
        public SystemBase AddSystem(string name)
        {
            ThrowIfDisposed();
            if (string.IsNullOrEmpty(name))
                throw new ArgumentException("系统名不能为空", nameof(name));

            for (int i = 0; i < _systems.Count; i++)
            {
                if (string.Equals(_systems[i].Name, name, StringComparison.Ordinal))
                    throw new InvalidOperationException($"系统 {name} 已挂载到该 World，不能重复挂载");
            }

            SystemBase system = SystemRegistry.Create(name, out int order);
            AddSystemCore(system, order, name);
            return system;
        }

        /// <summary>按系统名列表依次挂载（同一名字重复或未注册时抛异常）。</summary>
        public void AddSystems(IEnumerable<string> names)
        {
            if (names == null)
                throw new ArgumentNullException(nameof(names));
            ThrowIfDisposed();

            foreach (string name in names)
                AddSystem(name);
        }

        /// <summary>当前世界里按系统名挂载的系统名（按管线执行顺序；直接 AddSystem(实例) 挂的系统没有名字，不列出）。</summary>
        public IReadOnlyList<string> GetSystemNames()
        {
            if (_systems.Count == 0)
                return Array.Empty<string>();

            var names = new List<string>(_systems.Count);
            for (int i = 0; i < _systems.Count; i++)
            {
                if (!string.IsNullOrEmpty(_systems[i].Name))
                    names.Add(_systems[i].Name);
            }

            return names;
        }

        private void AddSystemCore(SystemBase system, int order, string name)
        {
            if (system == null)
                throw new ArgumentNullException(nameof(system));
            ThrowIfDisposed();

            if (system.IsBound)
                throw new InvalidOperationException($"{system.GetType().Name} 已绑定到某个 World");

            system.Bind(this);
            _systems.Add(new SystemRegistration(system, order, _nextSystemSequence++, name));
            _systems.Sort(CompareSystemRegistrations);
        }

        /// <summary>取已注册的某类型系统；没有则返回 null。</summary>
        public T GetSystem<T>() where T : SystemBase
        {
            for (int i = 0; i < _systems.Count; i++)
            {
                if (_systems[i].System is T match)
                    return match;
            }

            return null;
        }

        /// <summary>驱动一帧：清空上一帧事件 → 按序执行启用的系统。</summary>
        public void Update(float deltaTime)
        {
            ThrowIfDisposed();

            Events.ClearFrame();

            for (int i = 0; i < _systems.Count; i++)
            {
                SystemBase system = _systems[i].System;
                if (system.Enabled)
                    system.OnUpdate(deltaTime);
            }
        }

        /// <summary>
        /// 销毁所有存活实体 → 逆序解除系统 → 清空实体数据、注册表内容不动、事件队列。可重复调用。
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;

            if (_entities.Count > 0)
            {
                List<string> ids = SortedEntityIds();
                for (int i = 0; i < ids.Count; i++)
                {
                    var entity = new Entity(ids[i]);
                    _entities.Remove(ids[i]);
                    EntityDestroyed?.Invoke(entity);
                }
            }

            for (int i = _systems.Count - 1; i >= 0; i--)
                _systems[i].System.Unbind();

            _systems.Clear();
            _entities.Clear();
            Events.ClearFrame();
        }

        private string NewEntityId()
        {
            string id;
            do
            {
                id = Entity.NewId();
            } while (_entities.ContainsKey(id));

            return id;
        }

        private List<string> SortedEntityIds()
        {
            var ids = new List<string>(_entities.Keys);
            ids.Sort(StringComparer.Ordinal);
            return ids;
        }

        private static void CopyComponents(Dictionary<string, string> source, Dictionary<string, string> destination)
        {
            if (source == null)
                return;

            foreach (KeyValuePair<string, string> pair in source)
                destination[pair.Key] = pair.Value;
        }

        private static int CompareSystemRegistrations(SystemRegistration a, SystemRegistration b)
        {
            int order = a.Order.CompareTo(b.Order);
            return order != 0 ? order : a.Sequence.CompareTo(b.Sequence);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(World));
        }

        private readonly struct SystemRegistration
        {
            public readonly SystemBase System;
            public readonly int Order;
            public readonly int Sequence;

            /// <summary>按系统名挂载时的系统名；直接 AddSystem(实例) 挂的为 null。</summary>
            public readonly string Name;

            public SystemRegistration(SystemBase system, int order, int sequence, string name)
            {
                System = system;
                Order = order;
                Sequence = sequence;
                Name = name;
            }
        }
    }
}