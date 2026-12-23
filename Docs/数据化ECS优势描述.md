# 数据化 ECS 优势描述（Project Description）

> 用途：仓库 About / README 开头 / 项目介绍。按场景取用下面的「一句话版」「标准版」「长版」「英文版」。

---

## 一句话版（仓库 About / 简介）

Test Registry ECS Project —— 基于自研「数据化 ECS」的 Unity 战斗演示：**世界就是一份纯数据**（实体 GUID → 组件名 → JSON 字符串），快照即存档、即 30 Hz 权威联机同步包；含完整客户端菜单流程与 Host-Client 联机最小流程（左键攻击、右键喝药、双方状态 HUD）。

---

## 标准版（约 250 字）

Test Registry ECS Project 是一个基于自研「数据化 ECS」的 Unity 战斗演示工程。它只坚持一条约定：**世界就是一份纯数据**——每个实体只持有一个 GUID 和一张「组件名 → JSON 字符串」字典，系统做的事就是读写这份数据。

因此，存档就是世界快照，联机同步就是同一份世界快照，调试与回放也是同一份世界快照：`World.CaptureSnapshot()` / `World.RestoreSnapshot()` 一次到位，不需要为每个组件手写存档代码；新增组件只要加一个结构体并到 `ComponentRegistry` 注册一个名字，旧数据自动兼容。系统也不硬编码：`SystemRegistry` 按「名字 + order」从注册表挂载，单机世界（5 个系统）与 30 Hz 权威联机服（多挂 `player.command`）复用同一套核心、按需增减。

工程围绕它做了完整的客户端菜单流程（主菜单、世界存档、玩家档案、设置、暂停）与 TCP Host-Client 联机最小流程，并已验证：离线全量编译通过、无头断言全部通过。

---

## 长版（README / 项目介绍开头）

Test Registry ECS Project 是一个用 Unity 2022.3 写成的战斗演示工程，核心是一个自研的**数据化 ECS**：引用类型一律换成值类型，**整个世界就是一份可序列化、可深拷贝的纯数据文档**。

```
实体 Id（GUID） → { 组件名: JSON 字符串, ... }
c67b0d7e9287446cb653064828210f7e | health={"Current":100,"Max":100} | position={"Value":{"x":-3,"y":0,"z":0}} | ...
```

围绕这条约定，数据化 ECS 带来的好处贯穿了整个工程：

- **世界即快照，存档读档零胶水**：`World.CaptureSnapshot()` 把整世界拷成 `WorldSnapshot`，`World.RestoreSnapshot()` 整体还原（新增 / 更新 / 移除实体并触发 `EntityCreated` / `EntityDestroyed`）。世界存档里的 `StateData` 就是快照文本；每秒自动写回、退出前再存一次——没有单独的「存档数据类」，也没有逐组件的编解码系统（改造前的 `SaveData` / `SaveDataCodecSystem` 已被整块删掉）。
- **加组件不用改存档**：组件是 `struct`，自己声明字符串键（如 `Health.Key = "health"`），在 `ComponentRegistry` 注册一次就全流程可用：读写、快照、存档、联网自动带上它。默认走 `JsonComponentSerializer` 的 JSON codec（支持整数 / 浮点 / 枚举 / 嵌套 `struct`），也可以换成自定义 encode/decode；同一组件重复注册幂等、冲突注册立刻抛错。
- **数据与逻辑彻底分离**：系统只通过组件查询读写世界，不持有任何实体引用；`ViewData`（组件名 `view`）也是一个普通组件，表现层只是「按数据决定用哪个预制体」。实体 GUID 同时是场景 GameObject 的名字，读档重建时 GUID 能一一对上。
- **系统是可插拔的数据**：`SystemRegistry` 按「名字 + order」注册，`World.AddSystem(name)` / `AddSystems(names)` 按名字列表挂载——所以**不同世界可以挂不同的系统组合**：单机演示是世界 5 个系统（喝药 → 攻击 → 击退 → 移动 → 死亡），联机权威服只是多挂了一个 `player.command`（玩家指令结算），同一套 `World` / 组件 / 快照代码原样复用，不用开分支。
- **联机同步几乎零成本**：服务器 30 Hz 固定 tick，每个 tick `CaptureSnapshot().ToText()` 就是一帧同步包，客户端 `WorldSnapshot.Parse` → `RestoreSnapshot` 还原成本地只读世界。存档、联机、协议共用同一种数据格式和同一个快照实现——不需要为网络另写一套 DTO 序列化。
- **天然适合可复现与测试**：所有遍历 / 结算按实体 Id 序数排序，系统按 order 执行；快照文本是确定性的纯文本，可以逐行 diff、直接当断言输入。Core 的数据模型和 JSON 编解码不依赖 Unity 的序列化与场景系统，离线无头就能编译并跑整条真实链路：数据化内核断言、以及真实 TCP loopback 的双客户端联机冒烟测试（26 项断言）都已通过。
- **健壮、容错、向前兼容**：坏 JSON 按「没有该组件」处理而不抛异常；`WorldSnapshot.Parse` 永不抛异常（坏行跳过）；组件注册表里不认识的组件名在还原时**原样保留**（留给新版本处理）；浮点用 `InvariantCulture` + `"R"` 格式保证往返精度；`WorldSnapshot` 带格式版本号（当前 `v2`）。
- **所有状态都能落盘，没有特例**：连 `velocity`、`view` 这类瞬时 / 表现类组件也随世界一起持久化——整世界快照就是完整状态，不会出现「某个字段忘了存、读档后不一致」的问题。

> 代价也说清楚：快照文本用 JSON 字符串，体积和编码开销高于二进制，适合当前这种中小实体规模的演示；因为编解码统一收口在 `ComponentRegistry` 的 codec 后面，未来要换二进制格式只须替换 codec / 快照实现，业务代码和组件定义一行不用动。

围绕这套内核，工程还包含：完整的客户端流程（主菜单 → 世界存档列表增删改查 → 进入世界 → 暂停菜单 → 回主菜单；另有玩家档案列表）、数据化 UI（Panel 预制体 + View 脚本）、以及**最小可玩的 Host-Client 联机流程**——两名客户端各控制一个勇者，左键攻击、右键喝药，HUD 显示自己与对手的状态。

---

## 英文版（About）

**Test Registry ECS Project** — a Unity combat demo built on a self-made **data-driven ECS**: the whole world is a single pure-data document (entity GUID → component name → JSON string). The world snapshot *is* the save file and *is* the 30 Hz authoritative multiplayer sync packet — one `CaptureSnapshot()` / `RestoreSnapshot()` pair covers saving, loading and network sync alike. Components are plain structs registered once in a `ComponentRegistry`; systems are mounted by name from a `SystemRegistry`, so the single-player world and the 30 Hz headless server share the same core with different system lists. Comes with a full client menu flow and a minimal TCP Host-Client flow (left-click attack, right-click potion, HUD for both players).