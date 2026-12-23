# AGENTS.md — 编码代理 / 协作者指南（Test Registry ECS Project）

> 给在本工程里干活的人（或 AI 代理）看的速查：项目是什么、怎么跑、哪些约定不能破、改东西的固定套路、怎么验证。
> 细节以 `Docs/` 下专题文档为准（见文末索引）。**改动长期约定时请同步更新本文件与对应文档。**

| 项 | 值 |
| --- | --- |
| 引擎 | Unity **2022.3.62f3c1**（Windows）· URP 14.0.12 · Input System 1.14.2 · TMP 3.0.7 · uGUI 1.0.0 |
| 程序集 | 无 `.asmdef`：运行时代码全部进 `Assembly-CSharp`，`Assets/Game/Editor/*` 进 `Assembly-CSharp-Editor` |
| 代码规模 | `Assets/Game/**/*.cs` ≈ 69 个文件（66 运行时 + 3 Editor），约 9000 行 |
| 版本控制 | **git**（已 `git init`，分支 `master`，初始提交 `35d7c1c`）；根目录 `.gitignore` 忽略 `Library/`、`Logs/`、`Build/`、`Builds/`、`obj/`、`UserSettings/`、`.idea/`、`*.csproj`、`*.sln`、`.loomy-skill-learned-*` 与 `Assets/StreamingAssets/GameAssets/`（生成物）；`Assets/**/*.meta` 必须入库 |
| 语言 | 注释、XML 文档、UI 文案、文档全部**中文** |

---

## 1. 项目是什么

一个**自研「数据化 ECS」战斗演示 + 完整客户端菜单流程 + 最小 Host-Client 联机**的 Unity 工程：

- **单机演示**：`basic_world` 里勇者 vs 哥布林按 ECS 系统管线自动对战（喝药 → 攻击 → 击退 → 移动 → 死亡），带击退击飞 + 重力落地表现；
- **客户端**：主菜单（`SampleScene`）→ 世界存档列表 / 玩家档案列表 → 进世界 → 暂停菜单（Esc）；存档 = 整世界快照，每秒自动存一次；
- **联机**：主菜单「联机游戏」→ 创建主机（进程内权威服务器）或填地址加入 → 双方各控一个勇者（**左键攻击 / 右键喝药**），HUD 显示自己与对手的状态；另有 `net_server.unity` 当独立无头服。权威服务器 30 Hz 固定 tick，广播整世界快照文本。

三个贯穿全局的约定：**数据化 ECS**（世界 = 纯数据）、**服务层**（`ClientService` 唯一入口）、**UI = Panel 预制体 + View 脚本（不是 MVC）**。

---

## 2. 场景、运行与构建

| 场景 | 作用 | 关键对象 |
| --- | --- | --- |
| `Assets/Scenes/SampleScene.unity` | 初始场景（主菜单） | `[Game Bootstrap]`（挂 `ClientService`） |
| `Assets/Scenes/basic_world.unity` | 世界场景（单机战斗 / 联机世界） | `[ECS World]`（`EcsWorldBehaviour` + `BattleSceneTest`） |
| `Assets/Scenes/net_server.unity` | 独立无头服 | `[Net Server]`（挂 `ServerBootstrap`，端口 7777） |

三个场景都在 Build Settings 里（顺序：SampleScene → basic_world → net_server）。

**编辑器里跑**：打开 `SampleScene` → Play（主菜单）。等编辑器加载完，`UIPanelPrefabBuilder` 会自动重建缺失的 Panel 预制体并预烘字体汉字。

**编辑器菜单**（`Game/` 顶层）：

| 菜单 | 作用 |
| --- | --- |
| `Game/UI/Rebuild Panel Prefabs` | 用代码重建全部 `Assets/Game/Asset/Panel/*.prefab`（**会覆盖手改**） |
| `Game/Asset/Build Game Asset Bundles` | 把运行时资产打进 `Assets/StreamingAssets/GameAssets/gameassets` |
| `Game/Net/Build Headless Server (Windows)` | Server 子目标、只打 `net_server` → `Builds/Server/EcsServer.exe`（构建后自动恢复原构建子目标） |

**构建客户端**：直接 Build Settings / Build And Run 即可——`GameAssetBundlePreprocess`（`IPreprocessBuildWithReport`）会在构建前自动生成资产包（Standalone **Server** 子目标跳过）。
**无头服运行**：`Builds/Server/EcsServer.exe -batchmode -nographics`（默认监听 7777）。

---

## 3. 目录地图（`Assets/Game/`）

```
Server/
  Core/        World / Entity(GUID string) / ComponentRegistry / SystemRegistry / SystemBase /
               WorldSnapshot / EventQueue / EcsWorldBehaviour（场景对象 ↔ World 的桥）
  Gameplay/    BattleScenario（常量 / 建勇者与哥布林 / 系统列表）、CombatRules（选目标 / 算伤害）
               Components/*（各 struct + const string Key）、Events/*、Systems/*（6 个系统）
               PlayerCommandType（攻击 / 喝药）、Test/(BattleSceneTest 场景入口、EntityView 表现)
  Net/         NetProtocol（帧协议）、NetServer（权威世界 + 线程 I/O）、NetClient（连接 + 收快照）、
               NetPlay（联机客户端标记）、ServerBootstrap（net_server 场景入口）
Client/
  Common/      ClientService（唯一入口，跨场景常驻）、SceneNames、WorldSaveBridge（存档桥，单机用）
  Service/     AssetBundleService、UIService、InputService、InputMapNames、PlayerProfileService、
               WorldSaveService、NetService（联机 + 进程内主机）
  UI/          UIFactory、UITheme（搭 uGUI 的工具 + 配色；运行时只有 UIService 用来建 Canvas）
  View/        8 个 UIPanelView 页面脚本（含 NetView、HUD 版 GameView）+ 4 个行/弹窗辅助脚本（MonoBehaviour）
Editor/        UIPanelPrefabBuilder、GameAssetBundleBuilder(+Preprocess)、NetServerBuild
Asset/         Panel/（预制体，生成物）、Prefab/（hero、geblin）、Material/、Font/msyh SDF.asset、
               Input/Basic Input Action.inputactions、Sprite/Rounded16.png
```

依赖方向：**Client → Server 单向**。`Server/Core` 与 `Gameplay` 的逻辑代码**不要引用 Unity 物理 / 时间**（`Vector3` 数学可用；标 `[Serializable]` 的 struct 走 `ComponentRegistry` 的 JSON codec）；`Server/Core` 的序列化是纯 C#，可脱离 Unity 编译/测试。

---

## 4. 不能破的约定（改之前先看这里）

### 4.1 数据化 ECS
- `Entity` 只有 `string Id`（GUID 32 位十六进制，`Entity.NewId()`），值类型、可比较、`ToString()` 即 Id。
- 每个实体 = `Dictionary<组件名 → JSON 字符串>`；组件名 ↔ 结构体 ↔ codec 由 `ComponentRegistry`（`world.Registry`）统一管理；**所有组件都随世界快照持久化**，没有「瞬时状态不存」的特例。
- 存档 / 读档 / 网络同步都走 `World.CaptureSnapshot()` / `RestoreSnapshot()`；快照就是 `WorldSnapshot`，文本格式版本 `v2`，`WorldSnapshot.Parse` 只认这个版本。
- 世界可直接深拷贝 / 序列化：不要往组件或 World 里塞 Unity 对象引用、委托、静态状态。
- `World.Query<...>()` 返回**值拷贝快照**；同帧结算一律先按 `entity.CompareTo`（GUID 序数）排序，保证确定性。

### 4.2 组件与系统（新增的标准姿势）
- 组件：`struct Xxx : IComponentData` + `public const string Key = "..."`，在 `GameplayComponents.Register(registry)` 里 `registry.Register<Xxx>(Xxx.Key)`（幂等）。已有 key：`view`（Core 内建）、`health`、`attack`、`defense`、`potion`、`faction`、`attack.cooldown`、`position`、`velocity`、`player`（联机玩家主控 `{PlayerId}`）。
- 系统：`sealed class XxxSystem : SystemBase`，`public const string Key`，`GameplaySystems.Register(registry)` 里注册 + `BattleScenario.OrderXxx` 给 order。现有：`healthpotion 100 → player.command 150 → attack 200 → knockback 250 → movement 260 → death 300`。
- 系统之间**不互相引用**，只通过组件、`World.EventQueue`（帧首清空的帧内事件，`AttackEvent / HealEvent / DeathEvent`）通信。玩家指令不走 `EventQueue`（会被清空），走 `PlayerCommandSystem.EnqueueCommand`。
- 一个世界挂哪些系统由名字列表决定：`BattleScenario.AddSystems(world, systemNames)`；默认 `SystemNames`（5 个），联机服传 `PlayerSystemNames`（多 `player.command`）。
- `player` 组件 = 玩家主控：被 `HealthPotionSystem` / `AttackSystem` 跳过自动行为，只认玩家指令（`PlayerCommandSystem`）；选目标见 `CombatRules.TrySelectPlayerTarget`（敌对阵营优先，PvP 时选另一名玩家勇者）。改动伤害/选目标口径时改 `CombatRules`，别在两处各写一份。

### 4.3 实体 ↔ 场景表现
- `BattleSceneTest`（挂 `[ECS World]`）：注册系统管线 → 订阅 `World.EntityCreated/EntityDestroyed` → 建/销 `EntityView` GameObject；`ViewData.PrefabId` 对照 `hero` / `goblin` 取 `AssetBundleService` 的预制体。
- 联机客户端（`NetPlay.IsNetworkClient == true`）：**不挂本地系统、不建初始实体**，只注册组件 + 订阅事件，实体全部由服务器快照 `RestoreSnapshot` 产生（含 `EntityCreated`）。
- 位置表现：`EntityView` 在 `LateUpdate` 读 `Position`（不读 `Time.deltaTime`）。

### 4.4 UI（Panel 预制体 + View，不是 MVC）
- 预制体 `Assets/Game/Asset/Panel/*.prefab`（10 个）**由 `UIPanelPrefabBuilder` 代码生成**；手改会被重建覆盖。新 Panel 要加进生成器的 `PanelFiles` 列表并写一个 `BuildXxxPanel()`。
- View 脚本继承 `UIPanelView`：`PageId`、`InputMap`（打开时 UI 自动切到该输入 Map）、`OnBind/OnOpen/OnClose/OnUpdate`，控件引用为 `public` 字段（生成器里赋值）。
- 打开/关闭：`UI.OpenPanel<TView>(PanelKey)` / `ClosePanel` / `CloseAllPanels`；不要自己 `Instantiate`。
- **中文文案必预烘**：`UIPanelPrefabBuilder.UiCjkCharacters` 里是 `\uXXXX` 转义的全部用字（`msyh SDF` 不能运行时动态加字）。**新加中文文案 = 往这个串里补 `\uXXXX`**，否则界面出现 □。编辑器加载时会自动补烘（`TryAddCharacters`）。
- 主菜单/暂停/联机等页面切换都在 `ClientService` 与各 View 里直接调 `UI.OpenPanel`；`ClientService.Update` 里用 `Cancel`（Esc）弹 `PauseView`。

### 4.5 资产
- 资产键 = 相对 `Assets/Game/Asset` 的路径（可省扩展名、不区分大小写）：`Font/msyh SDF`、`Input/Basic Input Action`、`Panel/StartMenuPanel`、`Prefab/Hero`、`Material/blue`。统一走 `AssetBundleService.Load<T>(key)`。
- 编辑器下 `AssetDatabase` 直读；**打包后**从 `StreamingAssets/GameAssets/gameassets` 资产包读（`AssetBundleService.LoadFromBundle`，键 → 包内小写路径去前缀去扩展名）。资产包由 `GameAssetBundleBuilder.BuildAll()` 生成，构建 Player 前自动跑一次。
- 新增运行期资产：放到 `Assets/Game/Asset/<分类>/` 即可（同分类已有的跳过逻辑会自动带上），代码里用新 key 加载。

### 4.6 服务层
- `ClientService`（`[Game Bootstrap]` 上，`DontDestroyOnLoad`，重复实例自毁）创建并持有：`Assets / UI / Input / Profiles / WorldSaves / Net`，全部是它子物体上的服务组件；新服务按 `GetOrCreateService<T>` 方式加。
- `PlayerProfileService`（玩家档案）与 `WorldSaveService`（世界存档）是**两套独立数据**，不得互相改名/合并/替换。
- 进入 `basic_world`（`ClientService.OnSceneLoaded`）：单机 → 给 `[ECS World]` 挂 `WorldSaveBridge`（读档 / 每秒写档）；联机 → 不挂桥、不写档，`_net.AttachWorld(ecs)` 并打开 `GameView` HUD。
- 输入：`InputService` 跟随 `UIService.CurrentInputMap` 只启用一个 Map（`gameplay / start_menu / settings_menu / exit_menu / pause_menu`）；`gameplay` 里 `attack = J + 鼠标左键`、`potion = Q + 鼠标右键`、`cancel = Esc`、`move = WASD/方向键`。改键改 `Basic Input Action.inputactions`，Map/Action 名常量在 `InputMapNames.cs`。

### 4.7 联机（权威服务器）
- 角色：服务器持权威 `World`；**客户端只发指令、收快照**，本地世界是只读表现层（`NetService` 每个快照 `WorldSnapshot.Parse → RestoreSnapshot`）。
- 协议（`NetProtocol`）：TCP，每帧 = `int32 小端长度 | 1 字节类型 | 负载`，类型 `Hello 1 / Welcome 2 / Command 3 / Snapshot 4 / Reject 5`；`Version = 1`（**改协议内容必须 `Version++`**），默认端口 `7777`，`MaxFrameBytes = 1MB`。
- tick：**固定 30 Hz**（`NetProtocol.TickRate / TickSeconds`），用 `Time.unscaledDeltaTime` 累加固定步长（不看帧率、不受 `timeScale` 影响；卡顿不追帧）。`World` 只在主线程 `Update` 里访问；网络 I/O 在后台线程，只通过 `ConcurrentQueue` 交消息。
- **`Application.runInBackground = true`**（`NetService.Awake`、`ServerBootstrap.Start`）+ Player Settings Run In Background 已打开——不然窗口失焦就停 `Update`、tick 断掉。
- `NetService`：`StartHost(port)`（进程内 `NetServer` + 自己连 `127.0.0.1`）、`Join(address)`、`SendAttack/SendPotion`、`Leave()`、`AttachWorld(...)`；失败原因写 `LastError`（中文，可直接显示）。
- 存档 / 世界存档流程**不用于联机世界**（`WorldSaveBridge` 只在单机路径挂）。

### 4.8 代码风格
- 命名空间 `Game.Server.Core / Game.Server.Gameplay / Game.Server.Net / Game.Client.* / Game.EditorTools`；私有字段 `_camelCase`；`const string Key` 用组件/系统名；中文 `/// <summary>` 说明「做什么、为什么」；无行尾多余空格；不做无关注释。
- 与 Unity 扯上关系的尽量收在 `EcsWorldBehaviour` / `EntityView` / 服务层 / View 内，逻辑层保持可无头编译、可无头测试。

---

## 5. 常见改动配方

| 要做什么 | 步骤 |
| --- | --- |
| 加一个组件 | 新建 `Server/Gameplay/Components/Xxx.cs`（`struct:Xxx : IComponentData` + `Key`）→ `GameplayComponents.Register` 里加一行 → 要用就在系统里 `world.SetComponent/TryGetComponent<Xxx>` |
| 加一个系统 | 新建 `Server/Gameplay/Systems/XxxSystem.cs`（`SystemBase`、`Key`、`OnUpdate`）→ `BattleScenario` 加 `OrderXxx` → `GameplaySystems.Register` 注册 → 需要联机也生效就加进 `PlayerSystemNames` |
| 加一个页面 | 写 View（继承 `UIPanelView`，`PanelKey`、`PageId`、`InputMap`）→ `UIPanelPrefabBuilder` 写 `BuildXxxPanel()` 并挂进 `PanelFiles` → 打开处调 `UI.OpenPanel<XxxView>(XxxView.PanelKey)` → 新汉字补进 `UiCjkCharacters` |
| 加运行期资产 | 放 `Assets/Game/Asset/<类型>/` → 代码里 `Assets.Load<T>("<类型>/<名字>")`（或在 `AssetBundleService` 加便捷属性） |
| 加网络消息 | `NetProtocol` 加 `NetMessageType` + Build/TryDecode → **`Version++`** → `NetServer` 入站处理 / `NetClient` 收包分发 → 更新 `Docs/联机方案与最小流程说明.md` |
| 改战斗数值 / 规则 | 数值常量在 `BattleScenario`；选目标/伤害在 `CombatRules`；系统行为在对应 System |
| 改界面文案 | 文案在 `UIPanelPrefabBuilder`（生成器）里 → 新字补 `UiCjkCharacters` → 重建 Panel 预制体 |

---

## 6. 生成物 / 别手改（也别提交成"改动"）

- `Assets/Game/Asset/Panel/*.prefab`（`UIPanelPrefabBuilder` 生成，重建会覆盖）、`Assets/Game/Asset/Sprite/Rounded16.png`（生成）——**已入库的源头资产**（重建后变动属正常，随生成器一起提交）
- `Assets/StreamingAssets/GameAssets/gameassets`（`GameAssetBundleBuilder` 生成；构建前自动生成）——**已被 `.gitignore` 忽略**，不入库
- `Library/`、`obj/`、`Logs/`、`Temp/`、`Build/`、`Builds/`、`UserSettings/`、`*.csproj`、`*.sln`、`.idea/`——已被 `.gitignore` 忽略，不入库
- `.loomy-skill-learned-*`（工具侧技能快照目录，别动；已被忽略）
- 提交前先看 `git status`：不要把 `Library/`、`Build*/` 或生成资源包加进来；Unity 新生成的 `*.meta` 必须提交（否则 GUID 会变）
- 场景 `net_server.unity` 是脚本生成的 YAML（`[Net Server]` + `ServerBootstrap`），改动请用编辑器或谨慎手改并核对 GUID。

---

## 7. 怎么验证（做了就报实情，别虚构）

**首选：在 Unity 里跑。** Play `SampleScene`，看 Console 有无报错；联机按 `Docs/联机方案与最小流程说明.md` §7 跑 Host + Client。
打包后看 `%LOCALAPPDATA%\..\LocalLow\DefaultCompany\Test Registry ECS Project\Player.log`。

**Unity 不可用（编辑器正在被占用 / 不能启动 batchmode）时的离线校验**（本工程用过的做法）：

1. **离线编译**：用 Unity 自带的 Roslyn + Unity 生成的 `.csproj` 里的 `HintPath` 引用。
   `C:\Program Files\Unity\Hub\Editor\2022.3.62f3c1\Editor\Data\DotNetSdkRoslyn\csc.dll`（用 `C:\Program Files\dotnet\dotnet.exe` 运行），
   引用 `...\Data\NetStandard\ref\2.1.0\netstandard.dll` 与 `.csproj` 的 `<HintPath>` 列表（注意带空格的路径要引号、响应文件用 CRLF）；先编运行时（`Assets/Game/**/*.cs` 去掉 `Editor/`）再编 Editor（额外引用运行时 dll）。
2. **纯 C# 冒烟测试**：`Server/Core`、`Server/Gameplay`（逻辑）、`Server/Net` 可只引用 `UnityEngine.CoreModule.dll` + `UnityEngine.SharedInternalsModule.dll` 编译跑真 TCP loopback（`NetServer` + 两个 `NetClient` 手动推 tick）——`NetTest` 就是这么验的（26 项断言：Welcome/快照/攻击/冷却/喝药/断线/端口占用/Reject）。测完删掉临时目录，不要把临时脚本留在工程里。
3. **不能离线做的**：编辑器脚本（`UIPanelPrefabBuilder` 预制体/字体预烘、AssetBundle 构建、菜单构建）**必须在 Unity 里执行**；离线只能保证「编译过」。
4. **不要**在用户 Unity 编辑器开着时另起 `-batchmode` 同工程构建（工程锁冲突）。

**守护项（改完自查）**：
- [ ] 两个程序集离线/编辑器编译都过；改到的场景/预制体/菜单在文档里能对上
- [ ] 没破坏 4.1–4.8 的约定（快照格式、Key、order、预烘、资产包、`runInBackground`…）
- [ ] 新中文文案已补 `UiCjkCharacters`；新 Panel 已在生成器与 `PanelFiles`
- [ ] 相关 `Docs/*.md` 已同步（项目总览 / 数据化 ECS / 客户端与主菜单 / 联机说明）

---

## 8. 已知坑速查

| 现象 | 原因 / 处理 |
| --- | --- |
| 界面文字是 □ | 新汉字没进 `UiCjkCharacters` 预烘：回编辑器加载一次或补转义后重建预制体 |
| 打包运行没有 start_menu / 缺资产 | 资产包没生成：重新构建（构建前自动跑 `GameAssetBundleBuilder`）；看 Player.log 里的 `[AssetBundleService]` 行 |
| 打包后是"黑屏无 UI" | Build Settings 的构建子目标被切到了 Server（无头）；改回 Windows（Player）重新构建 |
| 窗口失焦后战斗/联机停了 | Unity 默认后台停 `Update`；已设 `Application.runInBackground = true` + Player Settings Run In Background（旧构建需重建） |
| 暂停时只有自己停了 | `timeScale = 0` 只影响本地；服务器 tick 用 `unscaledDeltaTime` 照跑。联机时"暂停"只停自己界面 |
| 读档后实体/血量不对 | 快照 `v2` 是唯一格式；旧档（无 `v2` 头）按新开档处理 |
| 存档写不进/列表不刷新 | `WorldSaveService.SetStateData` 不触发 `Changed`（桥每秒写档不刷列表） |
| 主菜单档案没了 | 玩家档案在 `PlayerPrefs`；编辑器下跨 Play 保留，清空用 `Edit > Clear All PlayerPrefs` |
| 改了 Panel 预制体后重建还原了 | 预制体是生成物：改生成器代码再 `Game/UI/Rebuild Panel Prefabs` |
| 联机 `Reject：协议版本不一致` | 两端代码/构建版本不同（`NetProtocol.Version`） |
| 联机 `无法连接主机` | 地址 / TCP 7777 防火墙 / 用同一份工程与本机 `127.0.0.1` 先试 |

---

## 9. 文档索引（`Docs/`）

| 文档 | 看它什么时候 |
| --- | --- |
| `项目总览文档.md` | **入口**：项目全貌、目录、各模块职责、已知限制 |
| `ECS架构设计方案.md` | ECS Core 的详细设计（World / Registry / Snapshot / 系统管线） |
| `数据化ECS与组件注册表说明.md` | 组件 Key / JSON 示例 / Registry / 系统注册 / 快照格式 |
| `客户端服务与主菜单说明.md` | 服务层、Panel + View 分层、输入 Map、各界面与流程、数据格式、AssetBundle |
| `场景视图与受击表现说明.md` | `EntityView`、预制体、受击击退/击飞/重力表现 |
| `联机方案与最小流程说明.md` | **联机**：NetServer/NetClient/Protocol、Host/无头服/客户端构建、玩家规则、HUD、运行步骤、限制 |
| `游戏流程测试报告.md` | 上一轮纯逻辑测试存档（**已过时**：当前演示已无弓箭手/倍击） |

> 本文件（根目录 `AGENTS.md`）是给代理的快速指南；与 `Docs/` 冲突时以 `Docs/` 为准，并回来修正本文件。