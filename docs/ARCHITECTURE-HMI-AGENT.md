# 通用上位机 Agent —— 系统架构设计

- 定位：在 `HmiBuilder`（Avalonia AI 对话客户端）之上，演进为**通用上位机 Agent**：根据客户需求，通过对话选择插件、自动装配、生成可编译的 C# 上位机应用。
- 本项目的既有实现（DeepSeek Harness UI 复刻）是 Agent 的**对话/编排前端**；本文件描述的是在其上扩展出的「上位机生成器」整体架构。
- 前置决策来源：与主理人的逐轮设计拷问（grilling），形成决策 D1–D25（见 §3）。
- 状态：**阶段 0 地基已落地**（`src/Hmi.Abstractions/`），其余为设计蓝图，按 `docs/ROADMAP-HMI-AGENT.md` 分期实施。

---

## 0. 一句话定位

> **Agent = 对话理解与提问（LLM）+ 确定性装配引擎（无 LLM）+ 固定宿主骨架 + 可插拔插件生态。** LLM 只负责「理解意图、收集需求、填写结构化 schema」，代码生成与编译由确定性模板引擎完成。这是「通用 agent 能稳定产出可编译 exe」的唯一保证。

---

## 1. 目标与边界

### 1.1 目标

1. **对内提效工具**（V1 不对外售卖）：把「接一个上位机项目」的重复劳动（选协议驱动、搭监控界面、接报警、出报表）沉淀为可复用的插件 + 装配包。
2. **通用装配引擎 + 插件生态**，而非「万能运行时」。V1 只打穿**数据采集监控（SCADA）类**，其余五类分期扩展。

### 1.2 覆盖的上位机类型（六类，分期）

| # | 类型 | 分期 | 说明 |
|---|------|------|------|
| 1 | 数据采集监控（SCADA） | **V1** | 最通用、插件化最成熟，且是其余五类「通信接入」的共同地基 |
| 2 | 设备控制与工艺配方（recipe/调参） | V2 | 复用 V1 通信 + 数据契约，新增配方下发 |
| 3 | 报表看板 | V3 | 复用 V1 数据，新增报表编排 |
| 4 | 3D 数字孪生 | V3 | 复用设备状态/点位，新增渲染 |
| 5 | MES/EAP 对接 | V4 | 复用通信，新增标准接口 |
| 6 | 视觉检测（算子管线） | V4 | 需独立 DAG 执行引擎，见 §5.4 |

### 1.3 明确不做（V1）

- 不对外售卖（对内提效）。
- 不生成含业务逻辑的源码（装配代码零逻辑）。
- 不做视觉检测（需独立 DAG 引擎，二期待办）。
- 不上 PostgreSQL / Redis（单机现场用 SQLite + 进程内总线；中心化阶段再上）。
- 不在交付的 exe 里嵌入 Agent（Agent 只在装配期存在）。
- 不做 Web 宿主（V1 仅 Avalonia 桌面宿主，架构预留 UI 层替换缝）。

---

## 2. 分层架构

```
┌─────────────────────────────────────────────────────────────────────┐
│  L5  对话/编排层 (Agent，含 LLM)                                       │
│   ┌──────────┐  ┌──────────────┐  ┌──────────────────────────────┐  │
│   │ 意图路由  │→│ 领域 Skill ×6 │→│ 需求 Schema 填写（强确认闸门）   │  │
│   │ (识别六类)│  │ (V1 只启用1) │  │ → 装配方案确认书（逐条勾选）     │  │
│   └──────────┘  └──────────────┘  └──────────────┬───────────────┘  │
│                                                  ▼                  │
│  L4  装配引擎层 (确定性，无 LLM)                                      │
│   ┌─────────────────────┐   ┌──────────────────────────┐            │
│   │ 依赖求解器           │   │ 声明式装配代码生成器        │            │
│   │ (NuGet.Protocol +   │   │ (AddPlugin<...> 模板)     │            │
│   │  restore，多源拉包)  │   │                          │            │
│   └─────────────────────┘   └──────────────────────────┘            │
│                          ▼                                          │
│  L3  宿主骨架层 (固定模板，非生成)                                     │
│   ┌────────────┐ ┌─────────────┐ ┌────────────────────────┐         │
│   │ Avalonia 宿主│ │ 内存事件总线 │ │ 核心数据契约 (强类型)   │         │
│   │ 壳 + plugins│ │ (约定 topic)│ │  + UI 工业主题/tokens    │         │
│   │ 目录        │ └─────────────┘ └────────────────────────┘         │
│   └────────────┘                                                    │
│  L2  插件层 (NuGet 包 = 五件套)                                       │
│   ┌──────────┐ ┌──────────┐ ┌──────────┐ ┌──────────┐ ┌──────────┐ │
│   │协议驱动  │ │数据采集  │ │报警引擎  │ │趋势/图表 │ │数字孪生  │ │
│   │(Modbus等)│ │          │ │          │ │          │ │(二期)    │ │
│   └──────────┘ └──────────┘ └──────────┘ └──────────┘ └──────────┘ │
│    每个 = 代码 + manifest.json + README + 默认配置 + 契约声明          │
│  L1  数据层                                                           │
│   ┌──────────────┐  ┌──────────────────┐                             │
│   │ SQLite 本地持久│  │ 私有 NuGet 源     │                             │
│   │ (V1，PG 后置) │  │ (BaGet/私有源)    │                             │
│   └──────────────┘  └──────────────────┘                             │
└─────────────────────────────────────────────────────────────────────┘
```

**核心设计原则**：LLM 只出现在 L5（理解 + 提问 + 填 schema）；L4 及以下是 100% 确定性的代码和模板。

---

## 3. 关键决策表（D1–D25，逐轮拷问定稿）

### 3.1 商业与范围

| # | 决策 | 结论 |
|---|------|------|
| D1 | 商业定位 | 对内提效工具，V1 不自研外售 |
| D3 | 范围策略 | V1 只做 1 个 skill 打穿（SCADA 类），其余占位 |
| D16 | 分期路线 | V1 采集监控 → V2 设备控制/配方 → V3 报表/数字孪生 → V4 视觉/MES |

### 3.2 装配产物

| # | 决策 | 结论 |
|---|------|------|
| D2 | 产出物 | Agent 生成 C# 工程 → 集成 NuGet → 编译 exe 交付 |
| D3/D18 | 工程形态 | 固定宿主骨架 + Agent 只生成「声明式装配代码」（`AddPlugin<...>`），零逻辑 |
| D4 | 可编译性 | 架构约束保证可编译（骨架强校验），而非 LLM 事后补救 |
| D5 | 插件加载 | exe = 宿主壳 + 外部 plugins 目录，dll 可热替换 |
| D19 | 运行期参数 | 客户可改参数走 JSON；装配结构走 C# |
| D20 | 业务数据 | 点表/报警规则由 Agent 生成占位模板，工程师后填 |
| D22 | 依赖解析 | 用 NuGet.Protocol + dotnet restore，不自研 NuGet 客户端 |

### 3.3 运行时

| # | 决策 | 结论 |
|---|------|------|
| D6 | 数据总线 | 中央内存事件总线 + 约定式数据契约 |
| D13 | 数据契约 | 混合型：核心 5~8 种强类型 interface 固化 + 长尾走 topic 弱类型 |
| D14 | topic 规范 | 命名规范文档 + manifest 声明 + 装配期连接校验（三者兼有） |
| D15 | 视觉分期 | 视觉需独立 DAG 执行引擎，明确放二期 |
| D23 | 数据库/中间件 | V1 砍 PG/Redis，SQLite + 进程内总线；中心化再上 |

### 3.4 Agent 机制

| # | 决策 | 结论 |
|---|------|------|
| D8 | 架构 | 路由编排层 + 六个领域 skill + 共享插件库 |
| D9 | Agent 机制 | 对话填 schema → 确定性模板引擎生成代码，LLM 不碰代码 |
| D10 | Schema | 需求/参数 schema 作为一等公民，Git 版本管理，与插件 manifest 强绑定 |
| D11 | Agent 生命周期 | 只在装配期存在，交付 exe 不含 Agent |
| D21 | 拉包流水线 | Agent 决策依赖 → 多源拉包 → 落地 plugins 目录 → 生成装配 → 编译 |
| D25 | Agent 与 UI | Agent 不生成 UI 布局，界面由插件控件 + 宿主布局框架拼出 |

### 3.5 插件与 UI

| # | 决策 | 结论 |
|---|------|------|
| D12 | 插件定义 | 插件 = NuGet 包 = 五件套（代码 + manifest + README + 默认配置 + 契约声明） |
| D17 | UI 技术 | V1 仅 Avalonia 一套宿主骨架，架构预留 UI 层可替换缝 |
| D24 | UI 主题 | 宿主骨架内置统一工业主题 + design tokens，插件只贡献内容控件 |

---

## 4. 已落地代码（阶段 0 地基）

阶段 0 已落地于 `src/Hmi.Abstractions/`，命名空间 `Hmi.Abstractions.*`。这是全项目地基，先于任何业务插件；装配引擎（`Assembly`）与模板库（`Templates`）亦位于该工程，统一技能目录位于 `src/HmiBuilder.Core/Skills/`（`HmiBuilder.Core.Skills`）。

### 4.1 目录结构

```
src/Hmi.Abstractions/
├─ Contracts/HmiContracts.cs    # 核心数据契约（强类型 interface + 枚举）
├─ Bus/TopicNames.cs            # topic 命名规范 + 通配符匹配
├─ Bus/IEventBus.cs             # 事件总线接口
├─ Bus/InMemoryEventBus.cs      # 进程内实现
├─ Plugins/PluginContracts.cs   # 插件五件套接口 + manifest 反序列化
├─ Assembly/                    # 装配引擎（描述/代码生成/编译/NuGet 解析/落盘与打包）
└─ Templates/                   # 界面模板契约、模板库与 manifest 加载器
```

### 4.2 核心数据契约（`Hmi.Contracts`）

公共基元 `IHmiData { Id, Source, Timestamp }`，六类核心数据：

| 接口 | 用途 | 关键成员 |
|------|------|----------|
| `IRealtimePoint` | 实时点位（SCADA 最基础单元） | `PointKey`、`Value`、`ValueKind`、`Unit`、`Quality` |
| `IAlarmEvent` | 报警事件 | `AlarmCode`、`Severity`、`State`、`AcknowledgedBy` |
| `IRecipe` | 配方（recipe/调参） | `Name`、`Version`、`Parameters`、`DeviceType` |
| `IDeviceStatus` | 设备运行/连接状态 | `DeviceId`、`State`、`IsConnected`、`Detail` |
| `ILogEntry` | 运行日志 | `Level`、`Category`、`Message` |
| `IAcquisitionSample` | 连续采样样本点 | `SeriesKey`、`Index`、`Value` |
| `IVisionResult` | 视觉结果（**占位，二期待办**） | `InspectionItem`、`Judgement`、`Score`、`Measurements` |

配套枚举：`HmiValueKind`、`HmiQuality`、`AlarmSeverity`、`AlarmState`、`DeviceState`、`LogLevel`、`VisionJudgement`。

辅助：`HmiContractHelper.NormalizeKey`（归一化 topic/键，避免大小写/空格导致对接失败）。

### 4.3 事件总线与 topic 约定（`Hmi.Bus`）

- `IEventBus`：`Publish` / `Subscribe`（返回 `IDisposable` 订阅句柄）/ `Subscriptions` / `PublishedTopics` / `FindDanglingSubscriptions`（装配期连接校验）。
- `InMemoryEventBus`：线程安全；订阅回调在发布线程同步调用（单机场景足够）。
- `TopicNames`：命名规范工厂方法，例如：
  - `Point(protocol, deviceId, point)` → `device.modbus.1.temp1`
  - `DeviceStatus(deviceId)` → `device.plc.1.status`
  - `Alarm(deviceId)` → `alarm.oven.1`
  - `Recipe(deviceType)` / `Acquisition(seriesId)` / `Log(category)`
- `TopicMatcher`：支持精确匹配、尾部通配符 `*`、单层通配符 `#`，大小写不敏感。

### 4.4 插件五件套契约（`Hmi.Plugins`）

| 类型 | 职责 |
|------|------|
| `IPluginBootstrapper` | 插件引导器：`PluginId` + `Configure(serviceCollection)`，宿主扫描 plugins 目录反射加载 |
| `IPluginManifest` | manifest 契约：`Id`、`Version`、`DisplayName`、`Description`、`Capabilities`、`Dependencies`、`ParameterSchema`、`TopicContracts` |
| `ITopicContract` | topic 契约：`Pattern`、`Direction`（Producer/Consumer）、`ContractType` |
| `PluginManifest` | manifest 反序列化实现（`FromJson`/`ToJson`） |
| `TopicContract` | topic 契约实现 |

> 注意：`PluginManifest.TopicContracts` 使用具体类型 `IReadOnlyList<TopicContract>`（而非接口），以便 `System.Text.Json` 无参构造反序列化。

---

## 5. 关键设计说明

### 5.1 为什么「LLM 不碰代码」

装配错误成本 = 重新生成 + 重新编译 + 重新部署，远高于「多问几句」。因此：
- LLM 自由度只放在「理解 + 提问」层；
- 一到「产出代码」就收敛成结构化 schema + 模板；
- 可测试、可复现、不会每次生成不同结果。

### 5.2 为什么「装配代码零逻辑」

只有装配代码是「声明式、无分支」，宿主骨架强校验，「一定编译得过」才真正成立。所有业务逻辑藏进插件。

### 5.3 为什么「插件 = NuGet 包 = 五件套」

manifest.json 是灵魂：它是「Agent 能否检索到、能否自动装配」的前提。没有 manifest 的 dll 不算插件。

### 5.4 视觉检测为什么独立（二期）

算子（滤波/定位/测量/匹配/深度学习推理）之间是**有向无环图（DAG）执行依赖**，还牵扯相机 SDK、图像内存、GPU、实时性。图像不能走普通 topic 总线（会卡死）。因此视觉需要独立的 DAG 执行引擎 + 图像专用通道，与普通事件总线模型分离。

### 5.5 为什么 V1 砍 PostgreSQL / Redis

单机现场（工控机）数据要低延迟实时 + 本地持久化，塞 PG 服务器是运维负担。Redis 在无跨进程需求时是「大厂标配」式的过度设计。架构已预留数据访问抽象层、总线抽象层，中心化阶段切换成本低。

---

## 6. 与现有工程的关系

- 现有 `HmiBuilder`（DeepSeek Harness UI 复刻）作为 **Agent 对话前端**复用，保留其 `IHarnessBackend` 契约与 MVVM 约束。
- 新增 `Hmi/` 契约层位于 `HmiBuilder.Core`（零 UI 依赖），符合「Core 不引用 Avalonia」的既有约束。
- 后续 L3 宿主骨架、L4 装配引擎、L2 插件将作为新工程/目录扩展，不破坏现有聊天客户端的测试。

---

## 7. 下一步

见 `docs/ROADMAP-HMI-AGENT.md`（分期施工计划）。阶段 0 完成后，下一步是**阶段 1：第一个打样插件（Modbus 协议驱动）+ 手写装配样例**，先证明「宿主骨架 + 插件 + 编译」闭环真能跑通，再谈自动化。
