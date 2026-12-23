# Test Registry ECS Project

一个用 Unity 2022.3 写成的**数据化 ECS** 战斗演示工程：**世界就是一份纯数据**——实体 GUID → 组件名 → JSON 字符串。快照即存档，快照即联机同步包；单机自动战斗、完整客户端菜单流程与最小 Host-Client 联机流程都跑在同一套内核上。

| 项 | 值 |
| --- | --- |
| 引擎 | Unity **2022.3.62f3c1**（Windows）· URP 14.0.12 · Input System 1.14.2 · TextMeshPro 3.0.7 |
| 语言 | C#（注释、文档、界面文案均为中文） |
| 规模 | `Assets/Game` 下 69 个脚本（66 运行时 + 3 Editor），约 9000 行 |
| 场景 | `SampleScene`（主菜单）· `basic_world`（世界 / 战斗）· `net_server`（无头专用服） |

---

## 核心：数据化 ECS

引用类型一律换成值类型 + JSON 字符串，世界里只存纯数据：

```
实体 Id（GUID） → { 组件名: JSON 字符串, ... }
c67b0d7e9287446cb653064828210f7e|health={"Current":100,"Max":100}|position={"Value":{"x":-3,"y":0,"z":0}}|...
```

这条约定带来的好处贯穿整个工程：

- **世界即快照，存档读档零胶水**：`World.CaptureSnapshot()` / `World.RestoreSnapshot()` 一次到位；世界存档里的 `StateData` 就是快照文本，每秒自动写回、退出前再存一次。没有单独的存档数据类，也没有逐组件的编解码系统（改造前的 `SaveData` / `SaveDataCodecSystem` 已整块删除）。
- **加组件不用改存档**：组件是 `struct`，自己声明字符串键（如 `health`），在 `ComponentRegistry` 注册一次就全流程可用——读写、快照、存档、联网自动带上它；JSON codec 可换成自定义实现。
- **数据与逻辑分离**：系统只按组件查询读写世界；`view` 也是普通组件，表现层只是数据的投影；实体 GUID 同时是场景 GameObject 的名字。
- **系统可插拔**：`SystemRegistry` 按「名字 + order」挂载系统——单机世界 5 个系统，联机权威服只多挂一个 `player.command`，同一套 `World` / 组件 / 快照代码原样复用。
- **联机同步几乎零成本**：服务器 30 Hz 固定 tick，`CaptureSnapshot().ToText()` 就是一帧同步包，客户端 `WorldSnapshot.Parse` → `RestoreSnapshot` 还原成本地只读世界。存档、联机共用同一种数据格式。
- **可复现、可测**：实体按 Id 序数遍历、系统按 order 执行；快照是确定性纯文本，可 diff、可直接当断言输入。Core 的数据模型与 JSON 编解码不依赖 Unity 场景与序列化，可离线无头编译与测试。
- **健壮**：坏 JSON 按「没有该组件」处理、`Parse` 不抛异常、未知组件名还原时原样保留、浮点用 `InvariantCulture` + `"R"` 往返精度、快照带格式版本号（`v2`）。

> 代价：JSON 文本比二进制大且慢，适合当前中小规模；编解码统一收口在 `ComponentRegistry` 的 codec 后面，将来换二进制只动 codec / 快照层，业务代码不动。

---

## 功能

| 模块 | 说明 |
| --- | --- |
| **单机战斗演示** | `basic_world` 里勇者 vs 哥布林按系统管线自动对战：喝药 → 攻击 → 击退 → 移动 → 死亡，带击退击飞与重力落地表现 |
| **客户端菜单流程** | 主菜单 → 世界存档列表（增删改查 / 搜索 / 双击进入）→ 世界场景 → 暂停菜单（继续 / 设置 / 退出回主菜单）；另有独立的玩家档案列表 |
| **世界存档** | 进入世界按保存的整世界快照还原，游戏中每 1 秒自动写回，退出前强制存一次 |
| **联机（最小可用流程）** | 主菜单「联机游戏」→ 创建主机（Host）/ 填地址加入（Client）。双方各控一个勇者，**左键攻击、右键喝药**，HUD 显示自己与对手的状态；服务器权威 + 30 Hz 快照同步 |
| **无头专用服** | `net_server` 场景只挂 `ServerBootstrap`，可构建为 Server Build 无窗口运行（`-batchmode -nographics`，默认 TCP 7777） |
| **打包运行** | 客户端可直接构建：构建前自动把资产打进 `StreamingAssets/GameAssets/gameassets` |

### 操作

| 输入 | 行为 |
| --- | --- |
| 左键 / J | 攻击（1 s 冷却，伤害 = max(1, 攻击力 - 目标防御力)） |
| 右键 / Q | 喝药（+20 生命，消耗 1 瓶；满血或无药无效） |
| Esc | 暂停菜单（联机时只停自己的界面，服务器照常跑） |

---

## 快速开始

1. 用 **Unity 2022.3.62f3c1** 打开工程，打开 `Assets/Scenes/SampleScene.unity`，点 Play；
2. 单机：主菜单「开始游戏」→ 世界存档列表 → 新建存档 → 双击该行 → 进入 `basic_world`，勇者自动打哥布林；
3. 联机：
   - **Host**：主菜单「联机游戏」→「创建主机（Host）」，本机开服并进入世界；
   - **Client**：主菜单「联机游戏」→ 地址填 `127.0.0.1`（或主机 IP）→「加入主机（Client）」，进入同一世界；
   - 或者用独立服务器：编辑器打开 `Assets/Scenes/net_server.unity` 直接 Play，或发菜单 `Game/Net/Build Headless Server (Windows)` 后用 `Builds/Server/EcsServer.exe -batchmode -nographics` 启动。

> 细节步骤与常见问题见 [Docs/联机方案与最小流程说明.md](Docs/联机方案与最小流程说明.md) §7。

---

## 架构一览

```mermaid
flowchart LR
    subgraph ClientProc["客户端进程（SampleScene → basic_world）"]
      CS["ClientService"] --> UIS["UIService / InputService"]
      CS --> NET["NetService"]
      CS --> SAVE["WorldSaveService / WorldSaveBridge"]
      NET --> LW["本地只读 World（RestoreSnapshot）"]
      LW --> VIEW["EntityView（按 view 组件建 GameObject）"]
    end
    subgraph ServerProc["权威服务器（Host 或 net_server 无头服）"]
      NS["NetServer（TCP · 30 Hz 固定 tick）"] --> AW["权威 World（系统管线）"]
    end
    NET -- "Hello / Command（攻击、喝药）" --> NS
    NS -- "Welcome / Snapshot 快照" --> NET
```

- **`Assets/Game/Server/Core`**：`World` / `Entity`（GUID）/ `ComponentRegistry` / `SystemRegistry` / `WorldSnapshot` / `EventQueue` / `JsonComponentSerializer`
- **`Assets/Game/Server/Gameplay`**：9 个玩法组件、6 个系统、事件（`AttackEvent` / `HealEvent` / `DeathEvent`）、`BattleScenario`（初始实体与系统列表）
- **`Assets/Game/Server/Net`**：`NetProtocol`（帧协议）、`NetServer`（权威世界 + 监听线程）、`NetClient`、`NetPlay`、`ServerBootstrap`（无头服入口）
- **`Assets/Game/Client`**：`ClientService`（常驻服务入口）＋ 6 个服务（资产 / UI / 输入 / 玩家档案 / 世界存档 / 联机）＋ 各 Panel 的 View 脚本
- **`Assets/Game/Editor`**：Panel 预制体生成器、资产包构建器、无头服构建菜单

### 系统管线（order 升序）

| order | 系统 | 做什么 |
| --- | --- | --- |
| 100 | `healthpotion` | 生命低于 50% 自动喝药（跳过玩家主控实体） |
| 150 | `player.command` | 结算玩家指令：攻击 / 喝药（仅联机权威服挂载） |
| 200 | `attack` | 按冷却自动攻击敌对目标（跳过玩家主控实体） |
| 250 | `knockback` | 受击击退击飞 |
| 260 | `movement` | 位置积分与重力落地 |
| 300 | `death` | 死亡结算与实体销毁 |

### 编辑器菜单

| 菜单 | 作用 |
| --- | --- |
| `Game/UI/Rebuild Panel Prefabs` | 用代码重建 10 个 Panel 预制体并预烘字体汉字 |
| `Game/Asset/Build Game Asset Bundles` | 生成 `StreamingAssets/GameAssets/gameassets`（构建客户端前也会自动生成） |
| `Game/Net/Build Headless Server (Windows)` | 构建无头专用服到 `Builds/Server/EcsServer.exe` |

---

## 文档

| 文档 | 内容 |
| --- | --- |
| [Docs/项目总览文档.md](Docs/项目总览文档.md) | 入口：项目结构、运行方式、内核与客户端服务、已知边界 |
| [Docs/数据化ECS与组件注册表说明.md](Docs/数据化ECS与组件注册表说明.md) | 数据化 ECS 主文档：GUID、`ComponentRegistry`、JSON codec、快照格式、系统注册表 |
| [Docs/联机方案与最小流程说明.md](Docs/联机方案与最小流程说明.md) | 权威服务器、协议、Host / 无头服跑法、运行步骤、已知限制 |
| [Docs/客户端服务与主菜单说明.md](Docs/客户端服务与主菜单说明.md) | 服务划分、Panel + View 分层、输入 Map、界面与数据格式 |
| [Docs/场景视图与受击表现说明.md](Docs/场景视图与受击表现说明.md) | 实体 ↔ GameObject、`EntityView`、受击表现 |
| [Docs/数据化ECS优势描述.md](Docs/数据化ECS优势描述.md) | 数据化 ECS 优势的项目描述（短 / 中 / 长 / 英文版） |
| [AGENTS.md](AGENTS.md) | 编码代理 / 协作者指南：约定、改动套路、验证方式、常见坑 |

---

## 已知限制

- 联机无插值 / 预测 / 断线重连 / 鉴权；超过 2 人时“对手”取 Id 最小的另一名玩家；
- 战斗不含技能、倍击、远程单位；美术为胶囊体，无动画与音效；
- 世界快照未记录系统名列表，读档不改变世界已挂的系统组合；
- 字体为预烘图集：新增界面文案后需回编辑器生成器重建一次（否则新字显示为 □）；
- 校验以离线编译 + 无头断言为主，场景 / 预制体 / UI 的最终表现以 Unity 内运行为准。