# ECS 架构与物品注册体系设计方案

| 项目 | 内容 |
| --- | --- |
| 文档版本 | v0.1（讨论稿） |
| 编写日期 | 2026-12-20 |
| 适用工程 | Test Registry ECS Project |
| 引擎环境 | Unity 2022.3.62f3c1 / URP 14.0.12 |
| 文档范围 | R1 ECS 基础架构、R1.1 场景视图绑定、R2 Registry 体系、R3 血瓶示例 |
| 文档状态 | 待评审：文中标注「待确认」的条目需要拍板后再进入实现；§3 已于 2026-12-22 按「数据化 ECS」实现口径更新（详见《数据化ECS与组件注册表说明.md》） |

## 1. 文档概述

### 1.1 目的与范围

本文档为「World / Entity / ComponentData / SystemBase 基础 ECS + ItemRegistry / EffectRegistry / ConditionRegistry 注册体系 + 血瓶物品」三项需求的设计基线，用于方案评审、分工与后续实现对照。

- 本期交付**仅包含项目文档**，不新增运行时代码；文中 C# 片段为设计签名与示意实现，落地时按此实现并补充单元测试。
- 本期**不考虑**：
  - 引入 Unity DOTS（`com.unity.entities`）包，路线选型见 §3.8 与附录 B；
  - 网络同步、服务器权威、存档读档、热更新；
  - 正式美术资源、动画与音效接入，View 仅做最小位移同步；
  - 大规模实体性能压测，但存储结构预留升级路径（§3.4）。

### 1.2 需求清单与追溯矩阵

| 编号 | 需求描述 | 设计章节 | 验收依据 |
| --- | --- | --- | --- |
| R1 | 基于 World、Entity、ComponentData、SystemBase 实现一个基本 ECS 架构 | §3 | 能创建/销毁实体、增删组件、系统按序处理（§6.8 用例） |
| R1.1 | 创建 Entity 时，场景中 `[ECS World]` GameObject 下同步创建对应 GameObject（name 为 id）并附带 View 脚本 | §4 | 层级、命名、View 挂载、销毁同步全部正确 |
| R2 | 增加 Registry 及 ItemRegistry、EffectRegistry、ConditionRegistry，Registry 使用字符串 id | §5 | 注册/查询/重复校验/冻结/引用校验全部通过 |
| R3 | 实现血瓶：使用条件为生命低于 50%，效果为恢复 20 生命 | §6 | §6.7 计算用例 + §6.8 验收清单 |

### 1.3 术语表

| 术语 | 含义 |
| --- | --- |
| World | ECS 世界容器：持有全部实体、组件存储、系统管线、事件队列和注册表入口 |
| Entity | 实体句柄，仅含整数 `Id`，本身不携带数据 |
| ComponentData | 纯数据结构组件（`struct`），无逻辑、无生命周期方法 |
| SystemBase | 系统基类，承载全部运行时逻辑，按 order 顺序执行 |
| Registry | 字符串 id → 条目（定义或处理器）的注册表，启动期注册、校验后冻结为只读 |
| ItemRegistry | 物品注册表：物品 id → `ItemDef`（名称、图标、条件 id 列表、效果 id 列表等） |
| ConditionRegistry | 条件注册表：条件 id → `ICondition` 可执行对象 |
| EffectRegistry | 效果注册表：效果 id → `IEffect` 可执行对象 |
| View | 挂在实体对应 GameObject 上的 `MonoBehaviour`，只读 ECS 数据做表现同步 |
| ViewBinder | 客户端服务：监听实体创建/销毁事件，维护 `[ECS World]` 下的 GameObject 与 View 生命周期 |
| ItemDef | 物品定义（不可变配置数据），通过字符串 id 引用条件和效果 |

### 1.4 前提与假设

1. 当前 `Assets/Game` 下只有空目录骨架（Client / Server / Shared），尚无任何脚本；本文档是首个设计基线，目录与命名可在评审时调整。
2. 本期为单机客户端本地 World，逻辑状态以 ECS 为唯一真相源；服务器复用 Shared 逻辑作为后续方向，不在本期实现。
3. 生命值采用**整数**（`int Current / Max`）；「低于 50%」按**严格小于**理解（恰好 50% 不可用）。
4. 自研轻量 ECS，不依赖 `com.unity.entities`（当前 `Packages/manifest.json` 也未引入）。
5. 文中命名空间（`Game.Shared.Core`、`Game.Shared.Gameplay`、`Game.Client.View`、`Game.Client.Service`）为拟定命名。

## 2. 总体架构

### 2.1 分层结构

```mermaid
flowchart TB
    subgraph CL["Client 表现层（Assets/Game/Client）"]
        UI["输入 / UI"]
        BS["GameBootstrap"]
        VB["ViewBinder"]
        VIEW["View (MonoBehaviour)"]
        ROOT["ECS World 根节点"]
    end

    subgraph SH["Shared 共享层（Assets/Game/Shared）"]
        subgraph CORE["Core/ECS 内核"]
            WORLD["World"]
            ENT["Entity / ComponentStore"]
            SYS["SystemBase 系统"]
            EVT["EventQueue"]
        end
        subgraph REG["Registry 与业务定义"]
            CAT["RegistryCatalog"]
            ITEM["ItemRegistry"]
            COND["ConditionRegistry"]
            EFF["EffectRegistry"]
            GAME["组件与系统：Health / Inventory / ItemUseSystem"]
        end
    end

    UI -->|写入 UseItemRequest| WORLD
    BS -->|创建并驱动 Update| WORLD
    WORLD --> ENT
    WORLD --> EVT
    WORLD --> SYS
    SYS --> GAME
    GAME --> ITEM
    GAME --> COND
    GAME --> EFF
    ITEM --> CAT
    COND --> CAT
    EFF --> CAT
    WORLD -.->|EntityCreated / EntityDestroyed| VB
    VB --> VIEW
    VB --> ROOT
    VIEW -.->|LateUpdate 只读 Position| WORLD
```

分层职责：

- **Shared/Core**：ECS 内核与通用 Registry 基类，不含任何业务概念，不引用 `MonoBehaviour` / 场景对象。
- **Shared/Gameplay**：业务组件、业务系统、ItemDef、条件与效果实现、事件定义；不引用 View，可供未来的 Server 复用。
- **Client/Service**：启动编排（`GameBootstrap`）、Registry 构建入口、`ViewBinder`、输入适配。
- **Client/View**：`View` 脚本与场景表现，只读 ECS 状态，不参与规则判定。
- **Client/Asset / Common**：预制体、图标等资源与客户端辅助常量、UI 展示逻辑。

### 2.2 核心原则

1. **单一真相源**：生命值、背包、位置等运行时状态只存在 ECS 组件中；View 不保存逻辑状态，也不回写组件。
2. **数据与逻辑分离**：`IComponentData` 只放数据；`SystemBase` 只放流程；条件/效果以「id → 可执行对象」插件化挂接，新增内容不改系统代码。
3. **单向依赖**：`Client → Shared`、`Server → Shared`；`Shared` 不引用 `Client`；ECS 内核不引用业务。建议后续用 asmdef（`Game.Shared` / `Game.Client` / `Game.Server`）固化边界。
4. **字符串 id 解耦**：跨数据引用（物品 → 条件 → 效果）一律使用字符串 id，不传递对象引用或枚举值，便于后续接入配置表。
5. **启动期校验、运行期快速失败**：Registry 在启动期完成注册 + 引用校验 + 冻结；运行期只读，找不到 id 抛出带上下文的明确异常（软路径用 `TryGet`）。

### 2.3 目录规划

| 路径 | 现状 | 规划内容 |
| --- | --- | --- |
| `Assets/Game/Shared/Core/ECS/` | 现有目录（空） | `World.cs`、`Entity.cs`、`IComponentData.cs`、`ViewData.cs`（内建视图描述组件）、`ComponentStore.cs`、`SystemBase.cs`、`EventQueue.cs`、`Query` 相关 |
| `Assets/Game/Shared/Core/Registry/` | 新增子目录 | `Registry.cs`、`IRegistry.cs`、`RegistryException.cs` |
| `Assets/Game/Shared/Gameplay/Components/` | 新增 | `Health.cs`、`Position.cs`、`Inventory.cs`、`UseItemRequest.cs` |
| `Assets/Game/Shared/Gameplay/Registry/` | 新增 | `RegistryCatalog.cs`、`RegistryValidationException.cs`、`RegistryCatalogFactory.cs` |
| `Assets/Game/Shared/Gameplay/Items/` | 新增 | `ItemDef.cs`、`ItemRegistry.cs`、`UseItemSystem.cs`、`ItemUsedEvent.cs`、`ItemUseFailedEvent.cs` |
| `Assets/Game/Shared/Gameplay/Conditions/` | 新增 | `ICondition.cs`、`ConditionContext.cs`、`ConditionRegistry.cs`、`HealthPercentBelowCondition.cs` |
| `Assets/Game/Shared/Gameplay/Effects/` | 新增 | `IEffect.cs`、`EffectContext.cs`、`EffectRegistry.cs`、`HealEffect.cs` |
| `Assets/Game/Client/Service/` | 现有目录（空） | `GameBootstrap.cs`、`ViewBinder.cs` |
| `Assets/Game/Client/View/` | 现有目录（空） | `View.cs` |
| `Assets/Game/Client/Asset/` | 现有目录（空） | `Prefabs/Views/*.prefab`、图标资源（`icon_health_potion` 等） |
| `Assets/Game/Client/Common/` | 现有目录（空） | UI 提示（监听 `ItemUseFailedEvent`）、客户端常量 |
| `Assets/Game/Server/` | 现有目录（空） | 预留：服务端权威 World，后续复用 Shared/Gameplay |
| `Assets/Tests/EditMode/` | 新增 | ECS、Registry、血瓶规则单元测试（Unity Test Framework 1.1.33 已在工程中） |
| `Docs/` | 新增 | 设计文档（本文件） |

## 3. ECS 内核设计（R1）

### 3.1 核心对象

> 2026-12-22 更新：内核已按「数据化 ECS」实现——引用类型全部替换成值类型（组件 JSON 字符串），
> 实体 Id 是 GUID 字符串，实体组件字典的 key 是组件名字符串（经 `ComponentRegistry` 查找 codec）。
> 实现细节与完整 API 见《数据化ECS与组件注册表说明.md》，本节只保留设计口径。

| 类型 | 形态 | 职责 |
| --- | --- | --- |
| `World` | `sealed class` | 实体生命周期、数据化组件存储（每实体一本「组件名 → JSON 字符串」字典）、`ComponentRegistry`、系统管线、事件队列 |
| `Entity` | `readonly struct` | 实体句柄，只有 `string Id`（GUID 的 32 位十六进制），`Entity.Null`（及 default）为空串 |
| `IComponentData` | 空接口 | 标记接口，所有组件以 `struct` 实现（值类型） |
| `ComponentRegistry` / `IComponentCodec` | `sealed class` / 接口 | 字符串组件名 ↔ 组件类型 ↔ JSON 编解码器 的双向查找与注册 |
| `JsonComponentSerializer` | `static class` | 纯 C# 轻量 JSON 编解码（值类型 / string / 枚举 / 嵌套 struct，不依赖 UnityEngine） |
| `WorldSnapshot` | `sealed class` | 整世界数据化快照（实体 GUID → 组件名 → JSON 字符串），含 `ToText` / `Parse` |
| `SystemBase` | `abstract class` | 系统基类：`OnCreate` / `OnUpdate` / `OnDestroy` |
| `EventQueue` | `sealed class` | 帧内游戏事件缓冲（成功/失败事件等），供 UI 与其它系统读取 |
| `RegistryCatalog` | `sealed class` | 三个业务注册表的聚合入口，校验并冻结 |

### 3.2 World

```csharp
namespace Game.Server.Core
{
    public sealed class World : IDisposable
    {
        public ComponentRegistry Registry { get; }   // 组件名 ↔ 组件类型 ↔ JSON codec（内建注册 "view"）
        public EventQueue Events { get; }

        // 实体生命周期回调（同步触发，用于场景表现层桥接）
        public event Action<Entity> EntityCreated;
        public event Action<Entity> EntityDestroyed;

        public World();
        public World(ComponentRegistry registry);

        public Entity CreateEntity(ViewData view = default);   // 生成新 GUID，写入可选 ViewData
        public void DestroyEntity(Entity entity);
        public bool IsAlive(Entity entity);
        public IReadOnlyList<Entity> GetAllEntities();          // 按 Id 序数升序

        public bool HasComponent<T>(Entity entity) where T : struct, IComponentData;
        public bool TryGetComponent<T>(Entity entity, out T value) where T : struct, IComponentData;
        public T GetComponent<T>(Entity entity) where T : struct, IComponentData;
        public void SetComponent<T>(Entity entity, T value) where T : struct, IComponentData;
        public bool RemoveComponent<T>(Entity entity) where T : struct, IComponentData;

        // 按字符串组件名直接读写 JSON：HasComponent(entity, key) / TryGetComponentJson / SetComponentJson / RemoveComponent

        public WorldSnapshot CaptureSnapshot();
        public WorldRestoreResult RestoreSnapshot(WorldSnapshot snapshot);

        public void AddSystem(SystemBase system, int order = 0);
        public T GetSystem<T>() where T : SystemBase;
        public void Update(float deltaTime);
        public void Dispose();
    }
}
```

**CreateEntity 步骤**

1. 生成新的实体 Id：GUID 的 32 位十六进制字符串（`Entity.NewId()`，与已有实体不重复）。实体 Id 跨世界稳定，存档里直接以它标识实体。
2. 为该实体建立空的组件字典（组件名 → JSON 字符串）。
3. 若 `view.PrefabId` 非空，通过 `SetComponent` 把 `ViewData` 编成 JSON 写入组件字典的 `"view"` 键。
4. 同步触发 `EntityCreated(entity)` —— 场景表现层在此按 `ViewData` 创建 GameObject（name = 实体 Id）。
5. 返回 `Entity`。

> 约定：`ViewData` 需要在**创建时**提供（`World.CreateEntity(new ViewData { PrefabId = "hero" })`），因为 `EntityCreated` 是同步回调。

**DestroyEntity 步骤**

1. 若实体不存活，直接返回（幂等，不抛异常）。
2. 从实体表移除该实体（连同组件字典；后续 `IsAlive` 返回 false，防止回调中重入）。
3. 触发 `EntityDestroyed(entity)` —— 场景表现层销毁对应 GameObject。

**Dispose 步骤**：对所有存活实体逐一移除并触发 `EntityDestroyed` → 逆序调用各系统 `OnDestroy` → 清空实体表与事件队列。可重复调用。

### 3.3 Entity

```csharp
namespace Game.Server.Core
{
    public readonly struct Entity : IEquatable<Entity>, IComparable<Entity>
    {
        public readonly string Id;                                  // GUID（32 位十六进制）

        public static readonly Entity Null = new Entity(string.Empty);
        public static string NewId() => Guid.NewGuid().ToString("N");
        public static bool IsValidId(string id) => Guid.TryParseExact(id, "N", out _);

        public Entity(string id) => Id = id;
        public bool IsNull => string.IsNullOrEmpty(Id);

        // 与场景中 GameObject 名称保持一致
        public override string ToString() => Id ?? string.Empty;

        public bool Equals(Entity other) => string.Equals(Id ?? string.Empty, other.Id ?? string.Empty, StringComparison.Ordinal);
        public int CompareTo(Entity other) => string.CompareOrdinal(Id ?? string.Empty, other.Id ?? string.Empty);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Id ?? string.Empty);
        // == / != 基于 Equals
    }
}
```

- 实体是纯值句柄，可安全存入组件字段、事件、请求。
- 悬空句柄通过 `World.IsAlive(entity)` 判定；遍历 / 结算顺序按 Id 序数升序（GUID 序，运行期确定）。

### 3.4 ComponentData 与存储（数据化：每实体一本 组件名 → JSON 字典）

**组件约定**

- `public struct Xxx : IComponentData`，加 `[Serializable]`；字段全部是**值类型 / string / 枚举 / 嵌套 struct**（`Vector3` 会编码成 `{"x":..,"y":..,"z":..}`）。
- 每个组件自己声明组件名：`public const string Key = "health";`，并在 `GameplayComponents.Register(world.Registry)` 里注册（`BattleScenario.AddSystems` / `CreateHero` / `CreateGoblin` 都会幂等调用；`ViewData` 由 `World` 构造时注册为 `"view"`）。
- 组件内**不放逻辑方法**；不持有 `UnityEngine.Object` / `GameObject` 引用，资源一律用字符串 key。
- 组件名不能包含 `|`、`=`、换行（快照文本分隔符）；JSON 由 `JsonComponentSerializer` 按公开字段序列化。

| 组件 | 组件名 | 字段 | JSON 示例 |
| --- | --- | --- | --- |
| `Health` | `health` | `int Current; int Max;` | `{"Current":100,"Max":100}` |
| `AttackPower` | `attack` | `int Value;` | `{"Value":12}` |
| `Defense` | `defense` | `int Value;` | `{"Value":2}` |
| `PotionBag` | `potion` | `int Count;` | `{"Count":2}` |
| `Faction` | `faction` | `FactionType Type;`（枚举存整数） | `{"Type":1}` |
| `AttackCooldown` | `attack.cooldown` | `float Interval; float Remaining;` | `{"Interval":1,"Remaining":1}` |
| `Position` | `position` | `Vector3 Value;` | `{"Value":{"x":-3,"y":0,"z":0}}` |
| `Velocity` | `velocity` | `Vector3 Value;` | `{"Value":{"x":0,"y":0,"z":0}}` |
| `ViewData` | `view`（内核内建） | `string PrefabId;` | `{"PrefabId":"hero"}` |

**存储方案**

| 方案 | 思路 | 结论 |
| --- | --- | --- |
| 类型化 SparseSet | `Dictionary<Type, SparseSet<T>>`，类型即钥匙，字段分散存 | 改造前实现，已被数据化存储取代 |
| **数据化字典（当前）** | 每个实体 `Dictionary<string, string>`：组件名（字符串）→ JSON 字符串；组件名经 `ComponentRegistry` 找 codec 编解码 | ✅ 采用：世界即纯数据，存档 / 读档 / 调试 / 回放同一套 codec，GUID 可直接按原 Id 重建实体 |
| Archetype / Chunk | 按组件组合分块存储 | 二期可选；本方案数值规模小，每次查询解码可接受，后续可加按组件名的解码缓存 |

- 泛型读写 `SetComponent<T>` / `TryGetComponent<T>` 会做一次 JSON 编码 / 解码（盒装）；坏 JSON 在 `TryGetComponent` 里按「没有该组件」处理，不打断世界运行。
- `World.CaptureSnapshot()` 拷贝全部实体的组件字典；`RestoreSnapshot(snapshot)` 以快照为准整体还原（移除快照没有的实体 / 按原 GUID 重建缺失实体 / 覆盖已有实体组件），语义详见《数据化ECS与组件注册表说明.md》§4。

### 3.5 查询

```csharp
// 返回值快照（按实体 Id 序数升序）；组件是 JSON 解码后的值拷贝，修改后需 SetComponent 写回
IReadOnlyList<(Entity entity, T component)> Query<T>() where T : struct, IComponentData;
IReadOnlyList<(Entity entity, T1 c1, T2 c2)> Query<T1, T2>()
    where T1 : struct, IComponentData
    where T2 : struct, IComponentData;
```

- 未注册的组件类型返回空结果；坏 JSON 的实体不会出现在结果里。
- 阶段一允许每次查询的列表分配（GC 可接受）；后续可改为可复用缓冲或结构体枚举器优化。
- 结构性修改（`DestroyEntity`）时 Query 已返回快照列表，循环内销毁是安全的。

### 3.6 SystemBase 与调度

```csharp
namespace Game.Shared.Core
{
    public abstract class SystemBase
    {
        protected World World { get; private set; }
        public bool Enabled { get; set; } = true;

        internal void Bind(World world) { World = world; OnCreate(); }
        internal void Unbind() => OnDestroy();

        protected virtual void OnCreate() { }
        public abstract void OnUpdate(float deltaTime);
        protected virtual void OnDestroy() { }
    }
}
```

- `World.AddSystem(system, order)` 时调用 `OnCreate`；`World.Dispose()` 时按注册逆序调用 `OnDestroy`。
- 2026-12-22：系统也可**按系统名挂载**——每个 `World` 自带 `SystemRegistry`（系统名 ↔ 系统类型 + 工厂 + 默认 order），`AddSystem(new XxxSystem(), order)` 的写法仍然可用；`world.AddSystems(系统名列表)` 按名新建实例并挂入管线，所以不同世界可以挂不同的系统组合（见《数据化ECS与组件注册表说明.md》§4.2）。
- 调度规则：每帧按 `order` 升序执行所有 `Enabled == true` 的系统；`order` 相同按注册顺序，保证确定性。
- 系统之间不直接互相引用，通过组件、`EventQueue` 和 `World.Registries` 通信。
- 一期单线程顺序执行；`World.Query` 的快照语义保证系统内安全性（无需 Job 依赖管理）。

### 3.7 帧循环

1. Unity `Update()` → `GameBootstrap` 调用 `World.Update(Time.deltaTime)`。
2. `World.Update` 开头调用 `Events.ClearFrame()` 清空上一帧的游戏事件（给 UI/其它系统留出一个完整的展示窗口）。
3. 按 `order` 升序执行系统：读取组件 → 修改组件 → 入队事件（可同时触发实体创建/销毁回调）。
4. Unity `LateUpdate()` → 每个 `View` 读取 `Position` 刷新 `Transform`；UI 读取 `EventQueue` 展示 `ItemUsedEvent` / `ItemUseFailedEvent`。
5. 下一帧回到第 2 步。事件的可见窗口为「本帧系统执行后 → 本帧 `LateUpdate`」。

### 3.8 ECS 路线选型

| 维度 | 自研轻量 ECS（本方案） | Unity DOTS（`com.unity.entities`） |
| --- | --- | --- |
| 依赖 | 无额外包，纯 C# | 需安装 entities 及配套包，学习曲线陡 |
| 命名契合度 | 直接用需求中的 World / Entity / ComponentData / SystemBase 命名 | 概念同名但 API 体系庞大（SystemAPI、Baker、Blob 等） |
| 「每个 Entity 对应一个 GameObject + View」 | 天然由 ViewBinder 桥接，完全可控 | DOTS 设计上不主张 GameObject-per-Entity，需自行桥接或改用 Entities Graphics |
| 性能上限 | 中小规模足够（数据化字典 + JSON 编解码，后续可加解码缓存 / 升级结构） | 大规模、多线程上限更高 |
| 可控性与调试 | 全量源码在手，便于按项目定制 | 受版本升级与内部实现约束 |
| 结论 | ✅ 本期采用 | 规模上量或明确需要 Burst/Jobs 时再评估迁移（对照见附录 B） |

## 4. 场景视图绑定（R1.1）

### 4.1 行为契约

1. World 初始化后，场景中存在唯一的 `[ECS World]` 根节点（由 `GameBootstrap` 创建）。
2. 每当 `World.CreateEntity(...)` 成功，同一调用内 `[ECS World]` 下出现一个子 GameObject：**名称等于 `entity.Id.ToString()`**，并挂有 `View` 组件（已 `Bind(world, entity)`）。
3. 若创建时提供 `ViewData.PrefabId`，则该 GameObject 由对应预制体实例化（随后重命名为 id）；否则为默认空 GameObject。
4. 每当 `World.DestroyEntity(entity)`，对应 GameObject 在当帧末被销毁，`View` 已解绑，不存在残留。
5. `View` 每帧 `LateUpdate` 将 `Position.Value` 写入 `transform.localPosition`；View **不写回**任何 ECS 组件。
6. 外部直接销毁 View 的 GameObject 时，仅解绑表现，不反向销毁实体；实体的生命周期只由 World 管理。

### 4.2 `[ECS World]` 根节点

场景层级示意：

```text
SampleScene
└─ GameRoot (GameBootstrap)
   └─ [ECS World]            ← WorldBootstrap 创建，唯一
      ├─ 1                  ← Player   (View，PrefabId = "player")
      ├─ 2                  ← 木桩     (View，默认空 GameObject)
      └─ 3                  ← 掉落血瓶 (View，PrefabId = "pickup_potion")
```

- 创建时机：`GameBootstrap.Awake`（注册表构建完成之后、创建任何实体之前），确保 `EntityCreated` 回调不会丢失。
- 本期不做 `DontDestroyOnLoad`；若后续有跨场景持久实体，再提升为常驻节点。
- World `Dispose` 时销毁根节点下全部子节点，并移除根节点自身（由 Bootstrap 负责回收）。

### 4.3 创建与销毁流程

```mermaid
sequenceDiagram
    participant G as 业务代码 / 系统
    participant W as World
    participant B as ViewBinder
    participant U as Unity 场景

    G->>W: CreateEntity(new ViewData { PrefabId = "player" })
    W->>W: 分配 Id（如 1），标记存活
    W-->>B: EntityCreated(Entity)
    B->>U: 在 [ECS World] 下实例化预置体或空物体
    Note over B,U: 重命名 go.name = entity.Id.ToString()（GUID 字符串）<br/>挂载 View 并 Bind(world, entity)
    W-->>G: 返回 Entity(1)

    G->>W: DestroyEntity(Entity(1))
    W->>W: 标记不存活
    W-->>B: EntityDestroyed(Entity)
    B->>U: 解绑 View，销毁 GameObject（当帧末）
    W->>W: 从全部组件存储移除 Id=1
```

### 4.4 View 脚本

```csharp
namespace Game.Client.View
{
    public sealed class View : MonoBehaviour
    {
        private World _world;
        private Entity _entity;

        public Entity Entity => _entity;

        public void Bind(World world, Entity entity)
        {
            _world = world;
            _entity = entity;
        }

        public void Unbind()
        {
            _world = null;
            _entity = Entity.Null;
        }

        private void LateUpdate()
        {
            if (_world == null || !_world.IsAlive(_entity))
                return;

            if (_world.TryGetComponent<Position>(_entity, out var position))
                transform.localPosition = position.Value;
        }
    }
}
```

职责边界：

- **只读** ECS（`TryGetComponent`），不调用 `SetComponent` / `DestroyEntity`。
- 只缓存 `World` 引用与 `Entity` 句柄，不缓存可变的游戏数值（血量、背包等）。
- `View` 可通过 `OnEntityDestroyed` 之外的方式（例如特效组件、Animator 参数）做表现层增强，但不参与规则判定。
- 约定 `Unbind` 由 `ViewBinder` 在销毁 GameObject 前调用；`OnDestroy` 不做反向 ECS 操作，避免重入。

### 4.5 ViewBinder 实现要点

```csharp
namespace Game.Client.Service
{
    public sealed class ViewBinder
    {
        private readonly World _world;
        private readonly Transform _root;
        private readonly Dictionary<string, GameObject> _prefabs; // PrefabId -> 预制体

        public ViewBinder(World world, Transform root, Dictionary<string, GameObject> prefabs);

        public void OnEntityCreated(Entity entity)
        {
            var prefabId = _world.TryGetComponent<ViewData>(entity, out var data) ? data.PrefabId : null;

            GameObject go = !string.IsNullOrEmpty(prefabId) && _prefabs.TryGetValue(prefabId, out var prefab)
                ? Object.Instantiate(prefab, _root)
                : new GameObject();

            go.name = entity.Id.ToString();      // 需求 1.1：名称就是 id
            go.transform.SetParent(_root, false);

            var view = go.GetComponent<View>() ?? go.AddComponent<View>();
            view.Bind(_world, entity);
        }

        public void OnEntityDestroyed(Entity entity)
        {
            // 阶段一不池化：按 id 找到子节点直接销毁
            var child = _root.Find(entity.Id.ToString());
            if (child != null) Object.Destroy(child.gameObject);
        }
    }
}
```

- `ViewBinder` 必须在创建任何实体**之前**订阅 `World.EntityCreated` / `World.EntityDestroyed`（见 §7.3 启动顺序）。
- 预制体查找表 `_prefabs` 由客户端资源配置提供，key 即 `ViewData.PrefabId`（可选做法：复用通用 `Registry<GameObject>` 管理）。
- 预制体自带 `View` 时直接复用，否则 `AddComponent<View>()` 补挂。

### 4.6 位置同步与边界情况

- **同步时机**：`View.LateUpdate` 在 `World.Update` 的系统执行完之后运行，当帧修改的 `Position` 当帧可见，无拖影。
- **变更检测**：阶段一每帧直接赋值（量级小、成本可忽略）；后续可比较 `Value` 并缓存 `Transform` 引用优化。
- **悬空判断**：`View` 持有 `World` 引用；`World.Dispose` 会对存活实体逐一触发 `EntityDestroyed`，由 Binder `Unbind` 并销毁 View（见 §3.2），`LateUpdate` 中的 `IsAlive` 检查再兜底。
- **顺序保证**：若未来对象池复用 GameObject，必须在复用前 `Unbind` 旧实体并在 `Bind` 后立即刷新一次表现，避免一帧闪旧位置。
- **仅展示**：GameObject 的 `Transform` 不反向驱动 `Position`（本期无物理/导航接入）；需要时由专门系统读取 `Transform` 写入组件。

## 5. Registry 注册体系（R2）

### 5.1 设计目标

- **数据驱动**：物品定义、条件、效果分别放在 `ItemRegistry` / `ConditionRegistry` / `EffectRegistry` 中，用字符串 id 关联；新增物品只需注册数据，不改系统代码。
- **类型安全**：每个注册表值类型明确（`ItemDef` / `ICondition` / `IEffect`），避免「万能 object 字典」。
- **启动期收敛**：注册 → 校验引用完整性 → 冻结为只读；运行期不再写。
- **可演进**：注册内容可从 C# 静态注册平滑切换到配置表（JSON/CSV）或 ScriptableObject，注册表 API 不变。

### 5.2 通用 Registry 设计

```csharp
namespace Game.Shared.Core
{
    public interface IRegistry
    {
        string Name { get; }
        int Count { get; }
        void Freeze();
    }

    public abstract class Registry<T> : IRegistry where T : class
    {
        private readonly Dictionary<string, T> _entries = new(StringComparer.Ordinal);
        private bool _frozen;

        protected Registry(string name) { Name = name; }

        public string Name { get; }
        public int Count => _entries.Count;
        public IReadOnlyDictionary<string, T> All => _entries;

        public void Register(string id, T value)
        {
            if (_frozen)
                throw new InvalidOperationException($"Registry '{Name}' 已冻结，禁止继续注册 id '{id}'");
            if (string.IsNullOrEmpty(id))
                throw new ArgumentException("id 不能为空", nameof(id));
            if (value == null)
                throw new ArgumentNullException(nameof(value));
            if (!_entries.TryAdd(id, value))
                throw new RegistryException($"Registry '{Name}' 已存在 id '{id}'，不允许重复注册");
        }

        public bool TryGet(string id, out T value)
            => _entries.TryGetValue(id ?? string.Empty, out value!);

        public T Get(string id)
            => TryGet(id, out var value)
                ? value
                : throw new RegistryException($"Registry '{Name}' 中找不到 id '{id}'");

        public bool Contains(string id)
            => id != null && _entries.ContainsKey(id);

        public void Freeze() => _frozen = true;
    }
}
```

| API | 行为 | 失败表现 |
| --- | --- | --- |
| `Register(id, value)` | 注册条目；空 id / null 值 / 重复 id 拒绝 | 抛异常（启动期 fail fast） |
| `Get(id)` | 取条目 | 抛 `RegistryException`，消息含注册表名与 id |
| `TryGet(id, out value)` | 软查询 | 返回 false，不抛异常 |
| `Contains(id)` | 判存在（用于校验） | — |
| `All` | 只读遍历全部条目（校验/调试） | — |
| `Freeze()` | 冻结后拒绝 `Register` | 之后注册抛 `InvalidOperationException` |

### 5.3 三个业务注册表

| 注册表 | id 含义 | 值类型 | 内容特点 |
| --- | --- | --- | --- |
| `ItemRegistry` | 物品 id（如 `health_potion`） | `ItemDef` | 纯数据定义：显示信息 + 条件 id 列表 + 效果 id 列表 + 消耗规则 |
| `ConditionRegistry` | 条件 id（如 `hp_below_50`） | `ICondition` | 可执行对象（策略模式），由参数构造 |
| `EffectRegistry` | 效果 id（如 `heal_20`） | `IEffect` | 可执行对象（策略模式），由参数构造 |

```csharp
public sealed class ItemRegistry : Registry<ItemDef>
{
    public ItemRegistry() : base("ItemRegistry") { }
}

public sealed class ConditionRegistry : Registry<ICondition>
{
    public ConditionRegistry() : base("ConditionRegistry") { }
}

public sealed class EffectRegistry : Registry<IEffect>
{
    public EffectRegistry() : base("EffectRegistry") { }
}
```

`ItemDef` 字段定义：

| 字段 | 类型 | 必填 | 默认 | 说明 |
| --- | --- | --- | --- | --- |
| `Id` | `string` | 是 | — | 必须与注册 key 一致（启动校验） |
| `DisplayName` | `string` | 是 | — | 显示名，如「血瓶」 |
| `Description` | `string` | 否 | `""` | 描述文本 |
| `IconKey` | `string` | 否 | `""` | 图标资源 key（字符串，不引用对象） |
| `MaxStack` | `int` | 否 | `1` | 最大堆叠，血瓶示例为 10 |
| `ConditionIds` | `IReadOnlyList<string>` | 否 | 空 | 使用条件 id 列表，语义为 **AND 全满足** |
| `EffectIds` | `IReadOnlyList<string>` | 否 | 空 | 效果 id 列表，按**声明顺序**执行 |
| `ConsumeOnUse` | `bool` | 否 | `true` | 使用成功后是否扣除 1 个 |

> 设计说明：条件与效果存「id 列表」而不是内联参数，使同一条件/效果可被多个物品复用，也便于配置表化；具体参数（阈值 0.5、恢复量 20）固化在注册该处理器时的构造参数里。若后续需要参数随物品变化，可扩展为 `EffectRef { string EffectId; ...参数 }` 结构。

### 5.4 条件与效果接口

```csharp
namespace Game.Shared.Gameplay
{
    public interface ICondition
    {
        bool IsMet(in ConditionContext ctx);
    }

    public interface IEffect
    {
        void Apply(in EffectContext ctx);
    }

    public readonly struct ConditionContext
    {
        public readonly World World;
        public readonly Entity User;     // 使用物品的实体
        public readonly Entity Target;   // 作用目标（默认 = User）
        public readonly ItemDef Item;

        public ConditionContext(World world, Entity user, Entity target, ItemDef item)
        { World = world; User = user; Target = target; Item = item; }
    }

    public readonly struct EffectContext
    {
        public readonly World World;
        public readonly Entity User;
        public readonly Entity Target;
        public readonly ItemDef Item;

        public EffectContext(World world, Entity user, Entity target, ItemDef item)
        { World = world; User = user; Target = target; Item = item; }
    }
}
```

- 条件/效果只依赖 `World` 与上下文，不依赖 Unity 场景，可直接在 EditMode 单测与未来 Server 中复用。
- 处理器由参数构造（如 `new HealthPercentBelowCondition(0.5f)`），**注册表是只读的，处理器应保持无状态**（参数构造后不修改）。

### 5.5 RegistryCatalog、初始化与冻结

```csharp
public sealed class RegistryCatalog
{
    public ItemRegistry Items { get; } = new ItemRegistry();
    public ConditionRegistry Conditions { get; } = new ConditionRegistry();
    public EffectRegistry Effects { get; } = new EffectRegistry();

    public void ValidateAndFreeze()
    {
        var errors = new List<string>();

        foreach (var (id, item) in Items.All)
        {
            if (item.Id != id)
                errors.Add($"ItemRegistry: 条目 id 不一致，key='{id}'，ItemDef.Id='{item.Id}'");

            foreach (var conditionId in item.ConditionIds)
                if (!Conditions.Contains(conditionId))
                    errors.Add($"ItemRegistry: 物品 '{id}' 引用了不存在的条件 '{conditionId}'");

            foreach (var effectId in item.EffectIds)
                if (!Effects.Contains(effectId))
                    errors.Add($"ItemRegistry: 物品 '{id}' 引用了不存在的效果 '{effectId}'");
        }

        if (errors.Count > 0)
            throw new RegistryValidationException(errors);   // 聚合所有错误一次性报告

        Items.Freeze();
        Conditions.Freeze();
        Effects.Freeze();
    }
}
```

> 归属说明：`RegistryCatalog` 聚合了三个业务注册表，文件放在 `Shared/Gameplay/Registry/`；`Shared/Core/Registry/` 只保留泛型 `Registry<T>` / `IRegistry`，避免 Core 反向依赖业务类型。

启动初始化顺序（由 `RegistryCatalogFactory.CreateDefault()` 统一执行，详见 §6.2、§7.1）：

1. 注册效果（`Effects.Register`）与条件（`Conditions.Register`）—— 被依赖方优先。
2. 注册物品（`Items.Register`），其 `ConditionIds` / `EffectIds` 写字符串 id。
3. `ValidateAndFreeze()`：校验 `ItemDef.Id == key`、条件/效果引用存在 → 全部通过后三表统一冻结。
4. 之后才创建 `World` 并创建实体；运行期不再注册。

注册数据来源选型：

| 来源 | 优点 | 缺点 | 结论 |
| --- | --- | --- | --- |
| **C# 静态注册**（`RegistryCatalogFactory`） | 强类型、可调试、无额外资产/格式 | 调数值需改代码重新编译 | ✅ 本期 |
| ScriptableObject 资产 | Unity 内可视化编辑、策划可调 | 需资产导入与 id 重复治理 | 二期候选 |
| JSON / CSV 配置表 | 导表、可热更、跨端共用 | 需解析、类型转换与二次校验 | 二期候选（保留 `Register` 接口即可平滑接入） |

### 5.6 id 规范

- 同一注册表内唯一；不同注册表之间允许同名（`heal_20` 不会与条件 id 冲突，因为分表存放）。
- 推荐格式：小写 + 数字 + 下划线 `snake_case`，正则 `^[a-z][a-z0-9_]*$`，长度 ≤ 64；区分大小写（`StringComparer.Ordinal`）。
- id 语义稳定：不复用已删除的 id 表示新含义，重命名需同步配置数据。
- 前缀可选（`item_` / `cond_` / `eff_`）；本期采用无前缀的短 id，靠分表区分类别。

| 示例 | 是否推荐 | 原因 |
| --- | --- | --- |
| `health_potion` | ✅ | 语义清晰、snake_case |
| `hp_below_50` | ✅ | 条件参数已体现在 id 中，便于阅读 |
| `heal_20` | ✅ | 同上 |
| `HealthPotion` | ❌ | 含大写 |
| `health potion` | ❌ | 含空格 |
| `health-potion` | ❌ | 含连字符，不利跨表/代码生成 |

### 5.7 错误处理矩阵

| 场景 | 发生时机 | 处理方式 |
| --- | --- | --- |
| 重复注册同一 id | 启动期 | `Register` 抛 `RegistryException`，启动中止 |
| 空 id / null 值 | 启动期 | `Register` 抛参数异常 |
| 冻结后继续注册 | 运行期 | `InvalidOperationException` |
| `Get` 查不到 id | 代码错误（硬编码 id 拼错） | `RegistryException`，消息含注册表名 + id；单测即暴露 |
| 物品引用了不存在的条件/效果 | 启动期 | `ValidateAndFreeze` 聚合报错，拒绝冻结（不进入游戏） |
| 运行时请求携带未知物品 id（如来自配置/网络） | 运行期 | `Items.TryGet` 返回 false → 走 `ItemUseFailedEvent(ItemNotFound)`，不抛异常 |
| 目标无 `Health` / 条件判定失败 | 运行期 | 正常业务失败，走 `ItemUseFailedEvent(ConditionNotMet)`，不消耗物品 |

## 6. 示例：血瓶（R3）

### 6.1 需求拆解

| 要素 | 落地项 |
| --- | --- |
| 物品 | 血瓶，id `health_potion`，使用成功后消耗 1 个 |
| 使用条件 | 目标当前生命值百分比 **严格小于 50%** → 条件 id `hp_below_50` |
| 使用效果 | 目标恢复 **20** 点生命，不超过上限 → 效果 id `heal_20` |
| 条件组合语义 | `ConditionIds` 全部满足才可生效（本期只有一条） |
| 失败语义 | 任一条件不满足 → 不生效、不消耗、发失败事件（附原因与失败条件 id） |

### 6.2 数据定义

**ItemRegistry**

| id | 名称 | 图标 key | 最大堆叠 | 条件 id | 效果 id | 使用后消耗 |
| --- | --- | --- | --- | --- | --- | --- |
| `health_potion` | 血瓶 | `icon_health_potion` | 10 | `hp_below_50` | `heal_20` | 是 |

**ConditionRegistry**

| id | 实现类 | 构造参数 | 语义 |
| --- | --- | --- | --- |
| `hp_below_50` | `HealthPercentBelowCondition` | `threshold = 0.5f` | 目标有 `Health`、`Max > 0`、`Current > 0` 且 `Current / Max < 0.5` |

**EffectRegistry**

| id | 实现类 | 构造参数 | 语义 |
| --- | --- | --- | --- |
| `heal_20` | `HealEffect` | `amount = 20` | `Current = min(Max, Current + 20)`（溢出封顶） |

```mermaid
flowchart LR
    DEF["ItemDef: health_potion"] -->|ConditionIds| C1["条件 id: hp_below_50"]
    DEF -->|EffectIds| E1["效果 id: heal_20"]
    C1 --> C2["ConditionRegistry: HealthPercentBelowCondition(0.5)"]
    E1 --> E2["EffectRegistry: HealEffect(20)"]
```

```csharp
public static class RegistryCatalogFactory
{
    public static RegistryCatalog CreateDefault()
    {
        var catalog = new RegistryCatalog();

        // 1) 条件：生命低于 50%（严格小于）
        catalog.Conditions.Register("hp_below_50", new HealthPercentBelowCondition(0.5f));

        // 2) 效果：恢复 20 点生命
        catalog.Effects.Register("heal_20", new HealEffect(20));

        // 3) 物品：血瓶
        catalog.Items.Register("health_potion", new ItemDef
        {
            Id = "health_potion",
            DisplayName = "血瓶",
            Description = "生命低于 50% 时可用，恢复 20 点生命。",
            IconKey = "icon_health_potion",
            MaxStack = 10,
            ConditionIds = new[] { "hp_below_50" },
            EffectIds = new[] { "heal_20" },
            ConsumeOnUse = true,
        });

        catalog.ValidateAndFreeze();   // 校验引用完整性 + 冻结为只读
        return catalog;
    }
}
```

### 6.3 相关组件

```csharp
namespace Game.Shared.Gameplay
{
    public struct Health : IComponentData
    {
        public int Current;
        public int Max;
    }

    public struct Inventory : IComponentData
    {
        public ItemStack[] Slots;
        public int Capacity;
    }

    public struct ItemStack
    {
        public string ItemId;
        public int Count;
    }

    public struct UseItemRequest : IComponentData
    {
        public string ItemId;   // 如 "health_potion"
        public Entity Target;   // Entity.Null = 使用者自己
    }
}
```

事件定义（入队失败/成功结果，供 UI 与后续系统消费）：

```csharp
public readonly struct ItemUsedEvent
{
    public readonly Entity User;
    public readonly Entity Target;
    public readonly string ItemId;

    public ItemUsedEvent(Entity user, Entity target, string itemId)
    { User = user; Target = target; ItemId = itemId; }
}

public enum ItemUseFailure
{
    None,
    ItemNotFound,        // 物品 id 不在 ItemRegistry
    InvalidTarget,       // 目标实体已销毁 / 无效
    NoItemInInventory,   // 背包没有该物品
    ConditionNotMet,     // 使用条件不满足（FailedConditionId 非空）
}

public readonly struct ItemUseFailedEvent
{
    public readonly Entity User;
    public readonly string ItemId;
    public readonly ItemUseFailure Reason;
    public readonly string FailedConditionId;   // 仅 ConditionNotMet 时非空

    public ItemUseFailedEvent(Entity user, string itemId, ItemUseFailure reason, string failedConditionId)
    { User = user; ItemId = itemId; Reason = reason; FailedConditionId = failedConditionId; }
}
```

背包辅助接口（静态 Helper，内部读写 `Inventory` 组件，本文不展开实现）：

| 方法 | 说明 |
| --- | --- |
| `InventoryHelper.HasItem(world, entity, itemId)` | 是否至少持有 1 个 |
| `InventoryHelper.Remove(world, entity, itemId, count)` | 扣除指定数量，为 0 时清空槽位 |
| `InventoryHelper.CreateWith(itemId, count, capacity)` | 构造初始背包（演示/测试用） |

### 6.4 条件与效果实现

```csharp
public sealed class HealthPercentBelowCondition : ICondition
{
    private readonly float _threshold;   // 0.5f 表示 50%

    public HealthPercentBelowCondition(float threshold)
    {
        if (threshold <= 0f || threshold > 1f)
            throw new ArgumentOutOfRangeException(nameof(threshold));
        _threshold = threshold;
    }

    public bool IsMet(in ConditionContext ctx)
    {
        if (!ctx.World.TryGetComponent<Health>(ctx.Target, out var health))
            return false;
        if (health.Max <= 0 || health.Current <= 0)   // 无效血量 / 死亡保护：视为不可用（Q4 待确认）
            return false;

        return (float)health.Current / health.Max < _threshold;   // 严格小于
    }
}

public sealed class HealEffect : IEffect
{
    private readonly int _amount;

    public HealEffect(int amount)
    {
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount));
        _amount = amount;
    }

    public void Apply(in EffectContext ctx)
    {
        if (!ctx.World.TryGetComponent<Health>(ctx.Target, out var health))
            return;   // 目标无 Health：效果无操作（由条件的充分性校验兜底）

        health.Current = Math.Min(health.Max, health.Current + _amount);
        ctx.World.SetComponent(ctx.Target, health);   // 值类型组件写回
    }
}
```

### 6.5 ItemUseSystem

```csharp
public sealed class ItemUseSystem : SystemBase
{
    public override void OnUpdate(float deltaTime)
    {
        // Query 返回值快照：先循环处理请求组件，安全移除
        foreach (var (entity, request) in World.Query<UseItemRequest>())
        {
            World.RemoveComponent<UseItemRequest>(entity);
            HandleRequest(entity, request);
        }
    }

    private void HandleRequest(Entity user, in UseItemRequest request)
    {
        var registries = World.Registries;

        // 1. 物品定义
        if (!registries.Items.TryGet(request.ItemId, out var item))
        {
            Fail(user, request, ItemUseFailure.ItemNotFound, null);
            return;
        }

        // 2. 目标解析：未指定则对自己使用
        Entity target = request.Target.IsNull ? user : request.Target;
        if (!World.IsAlive(target))
        {
            Fail(user, request, ItemUseFailure.InvalidTarget, null);
            return;
        }

        // 3. 背包至少持有 1 个该物品
        if (!InventoryHelper.HasItem(World, user, item.Id))
        {
            Fail(user, request, ItemUseFailure.NoItemInInventory, null);
            return;
        }

        // 4. 条件：全部满足才继续（AND）；失败不生效、不消耗
        var conditionCtx = new ConditionContext(World, user, target, item);
        foreach (var conditionId in item.ConditionIds)
        {
            if (!registries.Conditions.Get(conditionId).IsMet(in conditionCtx))
            {
                Fail(user, request, ItemUseFailure.ConditionNotMet, conditionId);
                return;
            }
        }

        // 5. 效果：按 ItemDef 声明的顺序依次执行
        var effectCtx = new EffectContext(World, user, target, item);
        foreach (var effectId in item.EffectIds)
            registries.Effects.Get(effectId).Apply(in effectCtx);

        // 6. 消耗（仅在全部成功之后）
        if (item.ConsumeOnUse)
            InventoryHelper.Remove(World, user, item.Id, 1);

        // 7. 成功事件
        World.Events.Enqueue(new ItemUsedEvent(user, target, item.Id));
    }

    private void Fail(Entity user, UseItemRequest request, ItemUseFailure reason, string conditionId)
        => World.Events.Enqueue(new ItemUseFailedEvent(user, request.ItemId, reason, conditionId));
}
```

处理顺序说明：**定义 → 目标 → 持有 → 条件（全部） → 效果（顺序） → 消耗 → 事件**。任何一步失败都立即结束且不产生副作用；请求组件无论成败均在帧内被移除（单帧请求语义）。

### 6.6 使用流程时序

```mermaid
sequenceDiagram
    participant UI as 输入 / UI
    participant W as World
    participant S as ItemUseSystem
    participant R as Registry 注册表
    participant T as 目标实体组件

    UI->>W: SetComponent(player, UseItemRequest { ItemId = "health_potion" })
    W->>S: World.Update → OnUpdate(dt)
    S->>W: Query UseItemRequest 快照
    S->>R: Items.TryGet("health_potion")
    R-->>S: ItemDef（条件 hp_below_50，效果 heal_20）
    S->>W: 检查目标与背包
    S->>R: Conditions.Get("hp_below_50").IsMet(ctx)
    R->>T: 读取 Health（49 / 100）
    T-->>R: true（49% 低于 50%）
    R-->>S: 条件满足
    S->>R: Effects.Get("heal_20").Apply(ctx)
    R->>T: Current = min(Max, 49 + 20) = 69
    S->>W: 扣除 health_potion × 1
    S->>W: Events.Enqueue(ItemUsedEvent)
    S->>W: RemoveComponent UseItemRequest(player)
```

### 6.7 用例与计算表

以下用例是 `ItemUseSystem` 的验收口径，需落成 EditMode 单元测试（直接构造 World 与组件，不依赖场景）。

| # | 使用前 HP | 条件判定（< 50%） | 结果 | 使用后 HP | 血瓶数量 |
| --- | --- | --- | --- | --- | --- |
| 1 | 100 / 100 | 100%，不满足 | 失败 `ConditionNotMet(failedConditionId = hp_below_50)` | 100 / 100 | 不变 |
| 2 | 50 / 100 | 恰好 50%，不满足（严格小于） | 失败 `ConditionNotMet` | 50 / 100 | 不变 |
| 3 | 49 / 100 | 49% < 50%，满足 | 成功 `ItemUsedEvent` | 69 / 100 | -1 |
| 4 | 30 / 100 | 满足 | 成功 | 50 / 100 | -1 |
| 5 | 20 / 100 | 满足 | 成功；40 / 100 仍低于 50%，可再喝一瓶 → 60 / 100 | 40 / 100 | -1 |
| 6 | 10 / 30（33.3%） | 满足 | 成功；`10 + 20 = 30`，封顶不溢出 | 30 / 30 | -1 |
| 7 | 0 / 100（死亡） | 不满足（`Current > 0` 保护，Q4 待确认） | 失败 `ConditionNotMet` | 0 / 100 | 不变 |
| 8 | 100 / 100 但目标无 `Health` 组件 | 条件 `IsMet` 返回 false | 失败 `ConditionNotMet` | — | 不变 |
| 9 | 背包中没有 `health_potion` | 前置检查不通过（不进入条件判定） | 失败 `NoItemInInventory` | 不变 | 不变 |
| 10 | 请求 `ItemId = "unknown_item"` | 前置检查不通过 | 失败 `ItemNotFound` | 不变 | 不变 |
| 11 | `Target` 指向已销毁实体 | 前置检查不通过 | 失败 `InvalidTarget` | 不变 | 不变 |
| 12 | 目标为自己以外的友方实体 | 目标自身 HP 49 / 100 | 成功，恢复目标 20，消耗使用者 1 个 | 目标 69 / 100 | -1 |

### 6.8 验收清单

**ECS 内核（R1）**

- [ ] `CreateEntity` 返回 `Id` 为 32 位十六进制 GUID 的实体，`IsAlive` 为 true；连续创建 Id 互不相同。
- [ ] `SetComponent` / `GetComponent` / `TryGetComponent` / `RemoveComponent` 行为正确，缺组件时 `GetComponent` 抛异常。
- [ ] `DestroyEntity` 后 `IsAlive` 为 false，组件全部移除，`EntityDestroyed` 只触发一次；重复销毁不抛异常。
- [ ] `Query<T>` 只返回含该组件的存活实体，值快照语义下循环内可安全增删组件。
- [ ] 系统按 `order` 升序执行；`Enabled = false` 时跳过；`World.Dispose` 触发 `OnDestroy`。

**场景视图绑定（R1.1）**

- [ ] 场景中存在唯一 `[ECS World]` 根节点（`GameBootstrap` 创建）。
- [ ] `World.CreateEntity()` 后同帧 `[ECS World]` 下出现名称等于 `entity.Id.ToString()` 的子节点，并挂有 `View`（已绑定同一实体）。
- [ ] 带 `ViewData { PrefabId = "player" }` 的实体使用对应预制体，名称仍被改写为 id；无 `ViewData` 时使用默认空物体 + `View`。
- [ ] `World.DestroyEntity` 后对应子节点在当帧末销毁，无残留节点。
- [ ] 修改 `Position` 后，下一 `LateUpdate` 时 `transform.localPosition` 与组件一致；`View` 不修改任何组件。
- [ ] 外部销毁 View 节点只解绑表现，不会反向销毁实体；`World.Dispose` 后根节点下无残留子节点。

**Registry（R2）**

- [ ] 三个注册表均以字符串 id 存取；`Register` / `Get` / `TryGet` / `Contains` / `Count` / `All` 行为符合 §5.2。
- [ ] 重复 id、空 id、null 值注册抛出明确异常；`Freeze` 后注册抛 `InvalidOperationException`。
- [ ] `Get` 不存在的 id 抛 `RegistryException`，消息同时包含注册表名与 id。
- [ ] `ValidateAndFreeze` 能一次报告全部缺失引用（物品引用了不存在的条件或效果 id）并拒绝冻结。

**血瓶（R3）**

- [ ] `ItemRegistry` 中存在 `health_potion`，`ConditionIds = ["hp_below_50"]`、`EffectIds = ["heal_20"]`、`ConsumeOnUse = true`。
- [ ] §6.7 的 12 条用例全部通过（以 EditMode 测试断言 HP、背包数量与事件类型/原因字段）。
- [ ] 条件失败时不产生任何副作用（HP 未变、未消耗），请求组件在同一帧被移除。
- [ ] 恢复量封顶：结果不超过 `Health.Max`，不出现负血量修正以外的溢出值。
- [ ] Play 模式演示：按 Q 键对 40 / 100 的玩家使用血瓶 → 变为 60 / 100，背包 -1；再次按 Q（60% ≥ 50%）→ 失败事件，UI 提示「生命低于 50% 时才能使用」且不消耗。

## 7. 启动流程与系统编排

### 7.1 启动顺序

1. **注册表**：`RegistryCatalogFactory.CreateDefault()` —— 注册效果/条件 → 注册物品 → `ValidateAndFreeze()`。
2. **场景根节点**：`GameBootstrap` 创建 `[ECS World]`（父节点 `GameRoot`）。
3. **World**：`new World(registries)`；创建 `ViewBinder(world, ecsRoot.transform, prefabs)` 并**立即订阅** `EntityCreated` / `EntityDestroyed`。
4. **系统**：`World.AddSystem(new ItemUseSystem(), 100)`。
5. **初始实体**：创建玩家（`Health { 40, 100 }`、`Position`、`Inventory` 含 2 个 `health_potion`），此时 `ViewBinder` 已生效，子节点 `1` 同步出现。
6. **驱动**：`Update()` 调 `World.Update(Time.deltaTime)`；`LateUpdate()` 由各 `View` 自动同步。

### 7.2 系统清单

| order | 系统 | 读取 | 写入 | 阶段 |
| --- | --- | --- | --- | --- |
| 100 | `ItemUseSystem` | `UseItemRequest`、`Health`、`Inventory`、`RegistryCatalog` | `Health`、`Inventory`、`EventQueue` | 本期实现 |
| 200 | `HealthSystem`（预留） | `Health` | `DeadTag` 等死亡处理 | 后续 |
| 900 | `EventCleanup`（内建） | `EventQueue` | 帧首清理，无需单独系统 | 内建于 `World.Update` |

### 7.3 Bootstrap 伪代码

```csharp
public sealed class GameBootstrap : MonoBehaviour
{
    [SerializeField] private GameObject playerPrefab;
    private World _world;
    private Entity _player;

    private void Awake()
    {
        // 1. 注册表：注册 → 校验 → 冻结
        var registries = RegistryCatalogFactory.CreateDefault();

        // 2. [ECS World] 根节点
        var ecsRoot = new GameObject("[ECS World]");
        ecsRoot.transform.SetParent(transform, false);

        // 3. World + ViewBinder（先订阅，再创建实体）
        _world = new World(registries);
        var prefabs = new Dictionary<string, GameObject> { { "player", playerPrefab } };
        var viewBinder = new ViewBinder(_world, ecsRoot.transform, prefabs);
        _world.EntityCreated += viewBinder.OnEntityCreated;
        _world.EntityDestroyed += viewBinder.OnEntityDestroyed;

        // 4. 系统
        _world.AddSystem(new ItemUseSystem(), 100);

        // 5. 初始实体（演示：玩家生命 40/100，携带 2 个血瓶）
        _player = _world.CreateEntity(new ViewData { PrefabId = "player" });
        _world.SetComponent(_player, new Health { Current = 40, Max = 100 });
        _world.SetComponent(_player, new Position { Value = Vector3.zero });
        _world.SetComponent(_player, InventoryHelper.CreateWith("health_potion", 2, 20));
    }

    private void Update()
    {
        _world.Update(Time.deltaTime);

        // 演示输入：Q 键使用血瓶
        if (Input.GetKeyDown(KeyCode.Q))
            _world.SetComponent(_player, new UseItemRequest { ItemId = "health_potion", Target = Entity.Null });
    }

    private void OnDestroy()
    {
        _world?.Dispose();
    }
}
```

### 7.4 运行期观察点

- Hierarchy：`GameRoot/[ECS World]/1`（名称即实体 id），选中可见 `View` 组件。
- 第一次按 Q：玩家 40 / 100 → 60 / 100，背包 2 → 1，成功事件。
- 第二次按 Q：60% 不小于 50%，失败事件 `ConditionNotMet` + `hp_below_50`，不消耗，UI 可提示。
- Console：注册表校验失败、重复注册等启动错误必须在进入游戏前暴露。

## 8. 待讨论问题

| 编号 | 议题 | 备选方案 | 当前默认/建议 | 状态 |
| --- | --- | --- | --- | --- |
| Q1 | ECS 内核路线 | 自研轻量 vs 官方 DOTS `com.unity.entities` | 自研轻量（命名完全对应需求，零依赖，View 桥接可控） | 待确认 |
| Q2 | 组件存储结构 | 数据化字典（组件名→JSON） vs SparseSet vs Archetype/Chunk | 已改为数据化字典（2026-12-22）：每实体 `组件名→JSON字符串` + ComponentRegistry codec；访问需 JSON 编解码，规模上量再评估缓存 / Archetype | 已落地 |
| Q3 | 是否所有实体都建 View | 全部建 vs 仅带 `ViewData`/Tag 的实体建 | 按 R1.1 全部建；预留 `NoView` 标签给纯逻辑实体（事件载体等） | 待确认 |
| Q4 | 死亡（0 HP）能否使用血瓶 | 字面「低于 50%」允许 vs 死亡保护不可用 | 默认不可用（`Current > 0`） | 待确认 |
| Q5 | 50% 边界 | `<` 严格小于 vs `<=` | `<`（严格低于） | 已按需求 |
| Q6 | 消耗时机与失败回滚 | 条件失败不消耗；效果抛异常是否回滚 | 条件全过才生效并消耗；效果实现约定不抛异常、不返回失败，充分性由条件承担 | 已建议 |
| Q7 | 多条件/多效果语义 | 条件 AND / OR；效果并行 / 顺序 | 条件 AND；效果按 `EffectIds` 声明顺序执行 | 已建议 |
| Q8 | 注册数据来源 | C# 静态 / ScriptableObject / JSON 配置表 | 本期 C#；`Register` 接口不变，后续平滑切换 | 待排期 |
| Q9 | 物品的存在形态 | 全部是 Registry 定义 vs 地上/背包物品为 Entity | 定义放 `ItemRegistry`；场景掉落物作为带 `ItemPickup` 组件的 Entity | 已建议 |
| Q10 | View 回收策略 | 直接 Destroy vs 对象池 | 本期 Destroy；实体量增大再上池（注意复用前 Unbind） | 已建议 |
| Q11 | 失败反馈 | 静默 vs `ItemUseFailedEvent` + 条件 id | 发事件附原因与失败条件 id，UI 负责文案 | 已建议 |
| Q12 | 服务端/网络权威 | 单机本地 vs 服务器权威 | 本期单机；Shared 逻辑不依赖 View，为后续服务端复用留口 | 后续 |
| Q13 | 系统驱动时机 | `Update` vs `FixedUpdate` | 本期 `Update`（`Time.deltaTime`）；需要确定性/联机时改 `FixedUpdate` | 已建议 |

> 进入实现前只需优先拍板 **Q1、Q3、Q4**；其余建议项可在实现中按当前默认执行并在评审记录中备案。

## 9. 里程碑建议

| 里程碑 | 内容 | 交付/验收 |
| --- | --- | --- |
| M1 ECS 内核 | `Entity`（GUID）、`World`（数据化字典）、`ComponentRegistry`、`WorldSnapshot`、`SystemBase`、`Query`、`EventQueue` | 无头验证覆盖 §6.8「ECS 内核」清单与《数据化ECS与组件注册表说明.md》§6 |
| M2 视图绑定 | `GameBootstrap`、`ViewBinder`、`View`、`[ECS World]` 层级 | §6.8「场景视图绑定」清单 + Play 模式层级检查 |
| M3 Registry 体系 | `Registry<T>`、三个业务注册表、`RegistryCatalog`、启动校验/冻结 | §6.8「Registry」清单 |
| M4 血瓶示例 | `Health` / `Inventory` / `UseItemRequest`、条件/效果实现、`ItemUseSystem`、事件 | §6.7 全部 12 条用例通过 |
| M5 集成与文档回填 | Q 键演示、失败提示、命名空间/asmdef 整理、修订本文档「待确认」状态 | 演示记录 + 文档 v1.0 |

## 附录 A 核心类型速查

| 类型 | 所在目录（拟定） | 说明 |
| --- | --- | --- |
| `World` / `Entity` / `IComponentData` / `ViewData` / `ComponentRegistry` / `JsonComponentSerializer` / `WorldSnapshot` / `SystemBase` / `EventQueue` | `Assets/Game/Server/Core/` | 数据化 ECS 内核（含内建视图描述组件） |
| `Registry<T>` / `IRegistry` / `RegistryException` | `Shared/Core/Registry/` | 通用注册表基类与异常 |
| `RegistryCatalog` / `RegistryValidationException` / `RegistryCatalogFactory` | `Shared/Gameplay/Registry/` | 业务注册表聚合、校验与默认注册入口 |
| `ItemDef` / `ItemRegistry` / `ItemUseSystem` / 物品事件 | `Shared/Gameplay/Items/` | 物品定义、系统、事件 |
| `ICondition` / `ConditionContext` / `ConditionRegistry` / `HealthPercentBelowCondition` | `Shared/Gameplay/Conditions/` | 条件接口、注册表与实现 |
| `IEffect` / `EffectContext` / `EffectRegistry` / `HealEffect` | `Shared/Gameplay/Effects/` | 效果接口、注册表与实现 |
| `Health` / `Position` / `Inventory` / `UseItemRequest` | `Shared/Gameplay/Components/` | 业务组件 |
| `GameBootstrap` / `ViewBinder` | `Client/Service/` | 启动与视图桥接 |
| `View` | `Client/View/` | 场景表现脚本 |

最小调用顺序：`CreateDefault()` → `new World(registries)` → 订阅 `ViewBinder` → `AddSystem(ItemUseSystem, 100)` → `CreateEntity` → `SetComponent` → `Update`。

## 附录 B 与 Unity DOTS 概念对照

| 本方案（自研轻量 ECS） | Unity DOTS（`com.unity.entities`） | 差异说明 |
| --- | --- | --- |
| `World` | `World`（Unity.Entities） | 同为容器；DOTS 有多个系统组（Simulation/ Presentation） |
| `Entity` | `Entity`（index + version 句柄） | DOTS 是整数索引句柄；本方案 Id 是 GUID 字符串（跨世界 / 存档稳定） |
| `IComponentData` | `IComponentData` | 同名；DOTS 要求 unmanaged（可 blittable）并配合 Baker 烘焙 |
| `SystemBase` | `SystemBase` / `ISystem` | DOTS 提供 `SystemAPI`、`IJobEntity`、Burst 调度，本方案为单线程顺序执行 |
| `World.Query<T>()` | `EntityQuery` / `SystemAPI.Query` | DOTS 查询由 Source Generator 生成并受 Chunk 结构约束；本方案按组件名在实体字典里取 JSON 解码 |
| `Registry<T>` + 字符串 id | 无内置等价物（常用 BlobAsset 或自建表） | 本方案注册表是业务层概念，与 ECS 内核解耦 |
| `ViewBinder` + `View`（每实体一个 GameObject） | 官方不主张 GameObject-per-Entity；可用 Entities Graphics 或自建桥接 | 本方案 R1.1 明确要求每个 Entity 有对应 GameObject 与 View |

如未来迁移 DOTS：`Shared/Gameplay` 中的条件/效果接口、ItemDef、字符串 id 注册表可基本保留；需要重写的是 ECS 内核、查询与系统实现、以及 View 桥接部分（DOTS 侧需补齐代际/Chunk 语义下的失效判断）。