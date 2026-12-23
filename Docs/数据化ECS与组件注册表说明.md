---
AIGC:
  Label: "1"
  ContentProducer: 001191340100MA8QP9WJ5400000
  ProduceID: 63bdd24d-846e-48bb-afd4-35ee5fceb54d:04d67022-55ab-4854-8899-b8977215f8a9
  ReservedCode1: ""
  ContentPropagator: 001191340100MA8QP9WJ5400000
  PropagateID: b332b29a-6cde-4dbf-8905-c12b69ced222:ad1b228a-3db7-4634-8562-6858385cb663
  ReservedCode2: ""
---
# 数据化 ECS 与组件注册表说明（ComponentRegistry / SystemRegistry / WorldSnapshot）

| 项目 | 内容 |
| --- | --- |
| 更新日期 | 2026-12-22 |
| 代码位置 | `Assets/Game/Server/Core/`：`Entity.cs`、`ComponentRegistry.cs`、`JsonComponentSerializer.cs`、`SystemRegistry.cs`、`World.cs`、`WorldSnapshot.cs`、`ViewData.cs`；`Assets/Game/Server/Gameplay/`：`Components/*.cs`、`GameplayComponents.cs`、`Systems/*.cs`、`GameplaySystems.cs`、`BattleScenario.cs` |
| 调用方式 | 整个世界的保存 / 还原就是 `World.CaptureSnapshot()` → `WorldSnapshot.ToText()` / `WorldSnapshot.Parse(text)` → `World.RestoreSnapshot(snapshot)` |

> 改造前的 `SaveData` 组件、`SaveDataCodecSystem`（整世界批量 `EncodeWorld` / `DecodeWorld`）与 `SaveDataSnapshot` 已删除：
> 数据化以后「实体 → 组件名 → JSON 字符串」的字典就是世界本身，不再需要一个外挂的存档组件和手写字段编解码系统。

## 1. 数据化 ECS 内核

核心约定：**引用类型全部替换成值类型 + JSON 字符串**，世界里只存纯数据。

| 类型 | 形态 | 说明 |
| --- | --- | --- |
| `Entity` | `readonly struct` | 只有一个 `string Id`（GUID 的 32 位十六进制，`Entity.NewId()` / `Entity.IsValidId(id)`），`Entity.Null`（以及 default）为空串；相等 / 排序按 Id 序数比较；`ToString()` 返回 Id（场景 GameObject 名） |
| `World` | `sealed class` | 每个实体持一本 `Dictionary<string, string>`：**组件名（ComponentRegistry 注册的字符串 key）→ JSON 字符串**；另有 `ComponentRegistry Registry`、`SystemRegistry SystemRegistry`、系统管线与 `EventQueue` |
| `ComponentRegistry` | `sealed class` | 维护「组件名 ↔ 组件值类型 ↔ codec」双向查找（见 §2） |
| `SystemRegistry` | `sealed class` | 维护「系统名 ↔ 系统类型 + 工厂 + 默认 order」，World 按系统名挂载系统（见 §4.2） |
| `IComponentCodec` / `ComponentCodec<T>` | 接口 / 泛型类 | `Key`（组件名）、`ComponentType`、`Encode(object) → string`、`Decode(string) → object` |
| `JsonComponentSerializer` | `static class` | 纯 C# 轻量 JSON（不依赖 UnityEngine，离线无头也能跑）：组件按公开字段编码成 JSON 对象字符串、再按组件类型读回 |
| `WorldSnapshot` / `WorldRestoreResult` | `sealed class` / `readonly struct` | 整世界数据化拷贝与还原统计（见 §4） |
| `ViewData` | `struct` | 内建组件，组件名 `"view"`，字段 `PrefabId` |

- **实体 Id 是 GUID 字符串**：`World.CreateEntity` 每次用 `Guid.NewGuid().ToString("N")` 生成，World 生命周期内唯一；存档里直接以该 GUID 标识实体，读档时按原 GUID 还原 / 重建。
- **组件字典的 key 是字符串组件名**：每个组件 struct 自己声明 `public const string Key = "..."`（如 `Health.Key = "health"`），注册时写进 `ComponentRegistry`；实体字典里只存这个字符串 key。
- **组件内容是 JSON 字符串**：`World.SetComponent<T>` 先按 `T` 在 `Registry` 查到 codec，再把组件值编码成 JSON 字符串写入 `entity.Components[codec.Key]`；`TryGetComponent<T>` 反过来取 JSON 字符串解码回 `T`（JSON 非法时按「没有该组件」返回 false，不抛异常）。
- **组件是值类型 struct**：`public struct Xxx : IComponentData`，加 `[Serializable]`，字段全部是值类型 / `string` / 枚举 / 嵌套 struct（如 `Vector3`），不持有 `GameObject` 等引用。
- 组件也可以按字符串名直接读写原始 JSON（`HasComponent(entity, key)` / `TryGetComponentJson` / `SetComponentJson` / `RemoveComponent`），供调试或工具使用；系统正常走泛型接口。

## 2. ComponentRegistry（组件注册表）

| 成员 | 说明 |
| --- | --- |
| `Register<T>(string key)` | 用默认 JSON codec（`JsonComponentSerializer.ToJson` / `FromJson<T>`）注册组件；同一组件 + 同一 key 重复注册忽略（幂等），与已有注册冲突抛异常 |
| `Register<T>(string key, Func<T,string> encode, Func<string,T> decode)` | 自定义编解码委托注册（特殊格式 / 兼容旧数据用） |
| `TryGetCodec(string key, out IComponentCodec)` | 按组件名查 codec |
| `TryGetCodec(Type componentType, out IComponentCodec)` | 按组件类型查 codec |
| `GetKey<T>()` | 取组件名；未注册抛 `InvalidOperationException` |
| `IsRegistered<T>()` / `Count` / `Codecs` | 查询 |

- `new World()` 时自动在内建注册表上注册 `ViewData`（`"view"`）；`new World(registry)` 用传入的注册表。
- 玩法组件由 `GameplayComponents.Register(registry)` 统一注册（`BattleScenario.AddSystems`、`CreateHero`、`CreateGoblin` 都会调用，幂等）。
- 组件名不允许包含 `|`、`=`、换行（快照文本的分隔符）。

## 3. 组件清单（组件名 ↔ 组件 ↔ JSON）

| 组件名（key） | 组件 | JSON 示例 |
| --- | --- | --- |
| `health` | `Health { int Current; int Max; }` | `{"Current":100,"Max":100}` |
| `attack` | `AttackPower { int Value; }` | `{"Value":12}` |
| `defense` | `Defense { int Value; }` | `{"Value":2}` |
| `potion` | `PotionBag { int Count; }` | `{"Count":2}` |
| `faction` | `Faction { FactionType Type; }`（枚举存整数值） | `{"Type":0}` |
| `attack.cooldown` | `AttackCooldown { float Interval; float Remaining; }` | `{"Interval":1,"Remaining":1}` |
| `position` | `Position { Vector3 Value; }` | `{"Value":{"x":-3,"y":0,"z":0}}` |
| `velocity` | `Velocity { Vector3 Value; }` | `{"Value":{"x":0,"y":0,"z":0}}` |
| `player` | `PlayerControl { int PlayerId; }`（联机：玩家主控标记） | `{"PlayerId":1}` |
| `view` | `ViewData { string PrefabId; }`（Core 内建） | `{"PrefabId":"hero"}` |

- 数值 / 浮点一律用 `InvariantCulture`（JSON 里是 `.` 小数点）；`float` 用 `"R"` 格式保证往返精度；NaN / Infinity 写成 `null`、读回为 0。
- 与改造前不同：现在**所有组件都随世界一起持久化**（含 `Velocity`、`ViewData`、`Defense` 等，没有「瞬时状态不存 / 缺组件不写键」的特例）。
- `JsonComponentSerializer` 支持的值字段：`int/long/short/byte`（及无符号）、`float/double/decimal`、`bool`、`string`、`enum`、嵌套 `struct`；不支持引用类型字段（string 除外）。

## 4. World API 与整世界快照

**实体与组件**

| 接口 | 说明 |
| --- | --- |
| `Entity CreateEntity(ViewData view = default)` | 生成新 GUID 的实体；`view.PrefabId` 非空时写入 `ViewData` 组件；同步触发 `EntityCreated` |
| `DestroyEntity(Entity)` / `IsAlive(Entity)` / `EntityCount` | 销毁（先移除实体数据再触发 `EntityDestroyed`）/ 存活判定 |
| `IReadOnlyList<Entity> GetAllEntities()` | 所有存活实体快照，按 `Id` **序数升序** |
| `HasComponent<T>` / `TryGetComponent<T>` / `GetComponent<T>` / `SetComponent<T>` / `RemoveComponent<T>` | 泛型组件读写：经 `Registry` 查组件名 + JSON 编解码；`GetComponent` 缺失时抛异常，`TryGetComponent` 对坏 JSON 返回 false |
| `HasComponent(entity, key)` / `TryGetComponentJson` / `SetComponentJson` / `RemoveComponent(entity, key)` | 按组件名直接读写 JSON 字符串 |
| `Query<T>()` / `Query<T1,T2>()` | 反序列化成值拷贝快照返回（按实体 Id 升序），修改后需 `SetComponent` 写回 |
| `Registry` | 本世界的 `ComponentRegistry` |
| `SystemRegistry` | 本世界的 `SystemRegistry`（系统名 ↔ 工厂 + order） |
| `AddSystem(SystemBase, order)` | 直接挂系统实例（无系统名） |
| `AddSystem(string)` / `AddSystems(IEnumerable<string>)` | 按系统名从 `SystemRegistry` 新建实例并挂入管线（名字未注册 / 同名重复挂载抛异常） |
| `GetSystemNames()` / `SystemCount` | 按系统名挂载的系统名（按管线执行顺序）/ 系统数量 |
| `GetSystem<T>` / `Update` / `Dispose` | 系统管线（`order` 升序，相同 order 按添加顺序）；`Dispose` 先清实体（触发 `EntityDestroyed`）再逆序解绑系统 |

**整世界快照与还原**

| 接口 | 说明 |
| --- | --- |
| `WorldSnapshot CaptureSnapshot()` | 把当前所有存活实体的「组件名 → JSON」字典**拷贝**成快照（实体按 Id 升序）；之后世界变化不影响快照 |
| `WorldRestoreResult RestoreSnapshot(WorldSnapshot snapshot)` | 以快照为准整体还原世界（见下）；返回 `{ Total, Created, Updated, Removed }`，`ToString()` 形如「共 2 个实体：新建 2，更新 0，移除 2」 |

`RestoreSnapshot` 语义（快照就是世界某一刻的完整数据）：

1. 世界里存在、快照里没有的实体（如上次已死亡的实体）→ `DestroyEntity`（触发 `EntityDestroyed`，场景 GameObject 销毁），计入 `Removed`；
2. 快照里有、世界里没有的实体 → **按原 GUID 新建**，先写入快照里的全部组件，再触发 `EntityCreated`（场景表现层按 `ViewData` 重建 GameObject），计入 `Created`；
3. 世界里已有的实体 → 组件字典整体替换为快照数据，计入 `Updated`；
4. 组件名注册表里不认识的条目也原样保留（交给后续版本处理）；`snapshot == null` 抛 `ArgumentNullException`。

### 4.1 `WorldSnapshot` 与文本格式（`ToText` / `Parse`）

| 成员 | 说明 |
| --- | --- |
| `const string FormatVersion` | 快照文本格式版本，当前 `"v2"` |
| `int Count` / `IEnumerable<string> EntityIds` / `IReadOnlyDictionary<string, Dictionary<string, string>> Entities` | 快照里的实体数 / 实体 Id（序数升序）/ 全部数据 |
| `bool TryGet(string entityId, out Dictionary<string, string> components)` / `Contains(entityId)` | 取某实体的组件字典 / 是否包含某实体 |
| `string ToText()` | 序列化成文本（存进世界存档用；空快照返回空字符串） |
| `static WorldSnapshot Parse(string text)` | 把文本解回快照（容错，永不抛异常；始终返回非 null） |

```
v2
c67b0d7e9287446cb653064828210f7e|view={"PrefabId":"hero"}|health={"Current":100,"Max":100}|attack={"Value":12}|attack.cooldown={"Interval":1,"Remaining":1}|potion={"Count":2}|faction={"Type":0}|position={"Value":{"x":-3,"y":0,"z":0}}|velocity={"Value":{"x":0,"y":0,"z":0}}
a9b4906511c342d6a266b10322c6a847|view={"PrefabId":"goblin"}|health={"Current":50,"Max":50}|attack={"Value":13}|defense={"Value":2}|attack.cooldown={"Interval":1,"Remaining":1}|faction={"Type":1}|position={"Value":{"x":3,"y":0,"z":0}}|velocity={"Value":{"x":0,"y":0,"z":0}}
```

- 首行是格式版本 `v2`；之后每行一个实体：`实体Id|组件名=JSON|组件名=JSON…`（实体按 Id 序数升序，组件按字典顺序）；
- 值用 `Uri.EscapeDataString` 转义（所以实际文本里 `{`、`"`、`:`、`,` 是 `%7B`、`%22`、`%3A`、`%2C`，不会出现 `|`、`=`、换行）；上面示例为了可读展示的是反转义后的样子；
- 没有组件的实体也占一行（只有实体 Id），保证实体存在性不丢；
- `Parse` 容错：null / 空串 / 首行不是 `v2`（例如旧版 `1|health.current=74|…` 逐字段文本）→ 返回空快照；实体 Id 不是合法 GUID（`Entity.IsValidId`）的行、键为空或带分隔符的段跳过；值反转义失败保留原文本。

### 4.2 系统注册表（`SystemRegistry`）与按名挂载

每个 `World` 自带一份 `SystemRegistry`（与 `Registry` 一样是实例级的），所以**不同世界挂的系统可以不一样**。

| 成员 | 说明 |
| --- | --- |
| `Register<T>(string name, int order = 0)` | 用无参构造注册系统：系统名 → 系统类型 + 工厂 + 默认 order；同名同类型重复注册忽略（幂等），与已有注册冲突抛异常 |
| `Register<T>(string name, Func<T> factory, int order = 0)` | 自定义工厂注册 |
| `IsRegistered(string)` / `IsRegistered<T>()` / `Count` / `Names` | 查询（`Names` 按注册先后） |
| `TryGetOrder(string, out int)` / `GetName<T>()` | 查登记 order / 按类型取系统名（未注册返回 null） |
| `Create(string name, out int order)` | 按系统名新建系统实例并带出登记 order（不挂到世界，由 `World.AddSystem(name)` 负责） |

- `World.AddSystem(string name)`：查 `SystemRegistry` → 新建实例 → `Bind(this)` → 按登记 order 入管线；同名系统在同一世界只能挂一次，名字未注册抛 `InvalidOperationException`。
- `World.AddSystems(IEnumerable<string> names)`：按列表依次挂载（列表顺序即同 order 时的先后）。
- `World.GetSystemNames()`：当前世界按名挂载的系统名（按管线执行顺序）；直接 `AddSystem(实例)` 挂的没有名字，不列出。
- 玩法系统各自声明系统名：`HealthPotionSystem.Key = "healthpotion"`、`PlayerCommandSystem.Key = "player.command"`（order 150，联机玩家指令）、`AttackSystem.Key = "attack"`、`KnockbackSystem.Key = "knockback"`、`MovementSystem.Key = "movement"`、`DeathSystem.Key = "death"`；`GameplaySystems.Register(registry)` 把它们连同 order（`BattleScenario.OrderHealthPotion = 100` … `OrderDeath = 300`）一起注册（幂等）。
- 系统名与组件名是两套独立的命名空间（都按字符串 key 查，但分别存在 `SystemRegistry` 与 `Registry` 里）。
- `BattleScenario.AddSystems(world, systemNames = null)`：注册玩法组件 + 玩法系统，再按 `systemNames`（默认 `BattleScenario.SystemNames`：喝药 → 攻击 → 击退 → 移动 → 死亡）挂载；传别的名字列表即可让这个世界的系统组合不同。
  - 联机权威服传 `BattleScenario.PlayerSystemNames`（比默认列表多一个 `player.command`）：带 `player` 组件的实体由 `PlayerCommandSystem` 按玩家指令出手/喝药，`AttackSystem` / `HealthPotionSystem` 会跳过它们的自动行为（只保留冷却计时）。详见 `Docs/联机方案与最小流程说明.md`。
- 注意：`WorldSnapshot`（§4.1）目前只存实体与组件，**不记录系统名列表**；读档不会改变世界已挂的系统（这一点留待后续快照 v3 再定）。

## 5. 与世界存档的对接（`WorldSaveBridge`）

`Assets/Game/Client/Common/WorldSaveBridge.cs`（由 `ClientService` 在 `basic_world` 场景加载后自动挂到 `[ECS World]` 上，`[DefaultExecutionOrder(1000)]` 保证在 `BattleSceneTest.Start` 创建初始实体之后运行）：

| 时机 | 动作 |
| --- | --- |
| `Start`（读档） | 取 `ClientService.Instance.WorldSaves.SelectedSave`；`StateData` 为空 → 新存档，保持初始战场；否则 `WorldSnapshot.Parse(StateData)` → `Count == 0` 记警告并按新开档处理 → `World.RestoreSnapshot(snapshot)`（初始战场里 GUID 对不上的实体被销毁，存档里的实体按原 GUID 重建，GameObject 随 `EntityCreated` / `EntityDestroyed` 同步增删） |
| 每 `_autoSaveInterval`（默认 1 秒，unscaled） | `World.CaptureSnapshot().ToText()` → `WorldSaveService.SetStateData(存档 id, 文本)`（文本没变则不写） |
| `OnApplicationQuit` / `OnDestroy` | 再存一次（若 `EcsWorldBehaviour` 已先销毁 World，因 `IsDisposed` 安全返回） |

- 没有 `ClientService` 或没选中世界存档（例如直接打开 `basic_world` 试玩）时桥不读不写，战斗照常跑。
- `WorldSave.StateData` 存的就是 `ToText()` 的文本；`WorldSaveService` 把它当成第 5 字段 Base64 存在 `save=` 行末尾（旧 4 字段记录仍可读，`StateData = ""` → 按新开档）。
- 改造前版本保存的旧快照文本（无 `v2` 头、实体 Id 是数字、逐字段键）会被 `Parse` 判为无法解析 → 该存档按新开档进入（不会把旧数据错误地塞进新结构）。

## 6. 验证（离线无头）

- 运行期脚本（新增 `SystemRegistry` / `GameplaySystems`）离线全量编译通过（仅有 `BattleSceneTest._heroPrefab/_goblinPrefab`、`EcsWorldBehaviour._dontDestroyOnLoad` 的序列化字段 CS0649 提示）。
- 无头 39 项断言全部通过，覆盖：
  - 实体：GUID 长度 32 / 互不相同 / `IsAlive` / `Entity.Null`；
  - 数据化存储：组件字典里 `health` 的值就是 `{"Current":100,"Max":100}`、`view` 为 `{"PrefabId":"hero"}`，`Position`（嵌套 `Vector3`）、`Faction`（枚举）能正确解码；
  - 注册表：按类型 / 按组件名查、幂等重复注册、冲突注册抛异常、未注册组件 `TryGet` 返回 false / `Set` 抛异常、自定义 codec、坏 JSON 按缺失处理；
  - 快照：`CaptureSnapshot → ToText → Parse` 往返一致（实体、组件键、JSON 值全等）；新世界还原（`Created 2 / Removed 2`）按原 GUID 重建实体、组件还原、事件触发；重复还原 `Updated 2`；
  - 战斗 + 死亡：哥布林死亡后的快照里没有它，新世界还原后不复活、勇者状态还原；
  - 容错：null / 空串 / 旧格式 / 乱行 / 无组件实体；`Dispose` 清空。
  - 系统注册表（28 项补充断言）：默认按名挂载 5 个系统且按 order 排序、幂等注册、同名重复挂载抛异常、未注册 / 空 / null 系统名抛异常、同类型换名 / 同名换类型冲突抛异常、自定义工厂、`GetName<T>` / `TryGetOrder` / `GetSystemNames`；两个世界分别挂 5 个与 1 个系统，没挂 `death` 的世界里 HP=0 实体存活（行为确实随系统组合不同）。