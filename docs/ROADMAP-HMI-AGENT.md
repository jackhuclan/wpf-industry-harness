# 通用上位机 Agent —— 分期施工计划

- 依据：`docs/ARCHITECTURE-HMI-AGENT.md`（决策 D1–D25）。
- 原则：**克制**（V1 只做一类）、**确定性**（LLM 不碰代码）、**复利**（装配包沉淀）。
- 状态：阶段 0 已落地；阶段 1 起为待办。

---

## 总览

| 阶段 | 名称 | 状态 | 核心交付 |
|------|------|------|----------|
| 0 | 地基（契约 + 总线 + 插件五件套接口） | ✅ 已完成 | `src/DshUiClone.Core/Hmi/` |
| 1 | 一个打样插件 + 手写装配闭环 | ✅ 已完成 | Modbus 驱动插件 + 宿主骨架 + 装配闭环测试 |
| 2 | Agent 装配引擎（确定性核心） | ✅ 已完成 | 装配描述模型 + 校验器 + 代码生成器 + 编译流水线 + 插件解析器 |
| 3 | 对话编排层（LLM，最后加） | ✅ 已完成 | 意图路由 + SCADA skill + 装配方案确认书 + NuGet 多源拉包 |
| 4 | UI 主题（科技感） | ✅ 已完成 | 工业主题 tokens（浅色专业风 + 深色）+ 宿主主题落地 + 监控界面样例 |
| 5 | 验收（对照硬指标） | ✅ 已完成 | PumpScada 真实需求端到端打通（路由→skill→装配→校验→代码生成→宿主加载） |

> ⚠️ **顺序铁律**：阶段 1（手写装配跑通）必须在阶段 2/3（自动化）之前。先证明「宿主骨架 + 插件 + 编译」这条路本身通，再谈让 Agent 来做，否则会同时调试两条未知链路。

---

## 阶段 0 · 地基（已完成）

### 交付清单

| 文件 | 说明 |
|------|------|
| `src/DshUiClone.Core/Hmi/Contracts/HmiContracts.cs` | 核心数据契约：`IHmiData` + 7 个强类型接口 + 7 个枚举 + `HmiContractHelper` |
| `src/DshUiClone.Core/Hmi/Bus/TopicNames.cs` | topic 命名规范 + `TopicMatcher` 通配符匹配 |
| `src/DshUiClone.Core/Hmi/Bus/IEventBus.cs` | 事件总线接口（含 `FindDanglingSubscriptions` 连接校验） |
| `src/DshUiClone.Core/Hmi/Bus/InMemoryEventBus.cs` | 进程内线程安全实现 |
| `src/DshUiClone.Core/Hmi/Plugins/PluginContracts.cs` | 插件五件套：`IPluginBootstrapper` / `IPluginManifest` / `ITopicContract` / `PluginManifest` / `TopicContract` |
| `tests/DshUiClone.Tests/Core/HmiBusTests.cs` | 12 个单测（topic 路由 / 发布订阅 / 取消订阅 / 悬空检测 / manifest 往返 / 归一化） |

### 验收

- `dotnet build` → 0 警告 0 错误。
- `dotnet test --filter HmiBusTests` → 12/12 通过。

---

## 阶段 1 · 一个打样插件 + 手写装配闭环（已完成）

**目标**：证明「宿主骨架 + 插件 + 编译」闭环真能跑通，先不引入 LLM。

### 任务（已完成）

1. **建宿主骨架工程**：`src/DshUiClone.Host`——Avalonia 空壳 + `PluginLoader`（plugins 目录扫描 + `IPluginBootstrapper` 反射 + `Configure` 注册）+ `HostBootstrapper`（内置 `InMemoryEventBus` 单例）。
2. **写第一个插件**：`src/Hmi.Plugin.ModbusTcp`——完整五件套（manifest.json 内嵌资源 / README / 默认配置 / 契约声明 / `ModbusTcpBootstrapper` 代码），阶段 1 用模拟数据源。
3. **手写装配闭环测试**：`tests/DshUiClone.Tests/Core/HostAssemblyTests.cs`——3 个用例（加载 manifest / 事件总线单例 / 发布订阅）。

### 验收（已完成）

- `dotnet build` → 0 警告 0 错误。
- `dotnet test --filter HostAssemblyTests|HmiBusTests` → 15/15 通过。

> 说明：真实 Modbus TCP 通信（非模拟）留到阶段 2；宿主界面为占位窗口，工业主题在阶段 4 落地。

---

## 阶段 2 · Agent 装配引擎（确定性核心，已完成）

**目标**：把「手写装配」升级为「确定性生成」，LLM 仍不介入。

### 任务（已完成）

1. **装配描述模型**：`src/DshUiClone.Core/Hmi/Assembly/AssemblySpec.cs`——`AssemblySpec`（应用名 + 插件列表）、`PluginSpec`（插件 id + 参数）、`AssemblyValidator`（校验 AppName/去重/manifest 存在/依赖/topic 契约连接）。
2. **声明式装配代码生成器**：`AssemblyCodeGenerator.cs`——输入 `AssemblySpec`，输出零逻辑 C# 装配清单，偏离模板抛 `AssemblyGenerationException`。
3. **编译流水线**：`CompilationPipeline.cs`——`dotnet build` + 解析 MSBuild 诊断（文件/行/错误码），失败自动定位。
4. **插件解析器**：`IPluginResolver.cs`——`IPluginResolver` 抽象 + `LocalFilePluginResolver`（本地文件解析，NuGet 多源拉包留阶段 3）。

### 验收（已完成）

- `dotnet build` → 0 警告 0 错误。
- `dotnet test --filter AssemblyEngineTests` → 12/12 通过（校验器/代码生成器/解析器）。

> 说明：真实 NuGet 多源拉包（NuGet.Protocol）留到阶段 3 接入私有源时实现；`LocalFilePluginResolver` 为占位。

---

## 阶段 3 · 对话编排层（已完成）

**目标**：在现有 `DshUiClone` 聊天前端上，加意图路由 + SCADA skill + 装配方案确认书 + NuGet 多源拉包。

### 任务（已完成）

1. **NuGet 多源拉包**：`src/DshUiClone.Core/Hmi/Assembly/NuGetPluginResolver.cs`——用 NuGet.Protocol 从多源查询+下载插件包，落地 plugins 目录（补全阶段 2 遗留的 `IPluginResolver` 真实实现）。
2. **意图路由 + 领域 skill 抽象**：`Hmi/Skills/DomainSkill.cs`——`IDomainSkill`（匹配置信度/需求问题清单/构建 AssemblySpec）+ `IntentRouter`；`ScadaSkill.cs`——SCADA 领域 skill（V1 启用，确定性关键词匹配）。
3. **装配方案确认书**：`Hmi/Skills/AssemblyProposal.cs`——`AssemblyProposal` + `ProposalBuilder`（客户逐条勾选确认后触发装配）。

### 验收（已完成）

- `dotnet build` → 0 警告 0 错误。
- `dotnet test --filter SkillOrchestrationTests` → 9/9 通过（意图路由/SCADA skill/确认书）。

> 说明：LLM 语义匹配尚未接入，V1 用确定性关键词匹配；NuGet 拉包真实验证需接私有源后冒烟。

---

## 阶段 4 · UI 主题（已完成）

**目标**：稳定、统一、专业的工业界面（浅色专业风，深色可选）。

### 任务（已完成）

1. **工业 design tokens**：`src/DshUiClone.Host/Styles/Tokens.axaml`——浅色专业风（Light）+ 深色（Dark）双主题，`hmi-*` 命名空间，含表面/边框/文字/状态色（绿橙红蓝灰）/数据可视化系列/状态胶囊底。
2. **度量 tokens**：`Styles/Metrics.axaml`——圆角阶梯、等宽数字字体（`hmi-font-mono`）、字号。
3. **通用样式**：`Styles/Base.axaml`——`hmi-panel`/`hmi-card`/`hmi-pill`/`hmi-value` 等样式类，插件 UI 组件继承本主题。
4. **宿主界面落地**：`MainWindow.axaml`——监控界面样例（状态栏 + 数值卡片 + 点位面板），全用 `{DynamicResource hmi-*}`。
5. **可视化 demo**：`docs/theme-preview/hmi-theme-demo.html`（浅色专业风预览）。

### 验收（已完成）

- `dotnet build` → 0 警告 0 错误。
- `dotnet test --filter HmiThemeGuardTests` → 3/3 通过（Light/Dark 键对齐 + 关键色值 + metrics）。

> 说明：插件 UI 组件规范 = 插件只提供内容控件、继承宿主 `hmi-*` 主题（决策 D24/D25）。

---

## 阶段 5 · 验收（已完成）

**目标**：用真实 SCADA 需求验证端到端链路。

### 验收标杆

以真实项目 **智慧加压站 PumpScada**（免费开源 SCADA，Modbus TCP/RTU、5 泵 5 水箱、实时告警、趋势曲线）为需求输入，覆盖其 SCADA 核心能力（通信/点位/报警/趋势/台账）。

### 任务（已完成）

1. **补齐 SCADA 核心插件**：`projects/PumpScada/plugins/Hmi.Plugin.AlarmEngine`（报警引擎，四级阈值 + 死区 + 确认/抑制，阶段 5 占位实现阈值判断）、`projects/PumpScada/plugins/Hmi.Plugin.TrendChart`（趋势图，订阅点位累积历史值）。
2. **设备台账契约**：`HmiContracts.cs` 新增 `IEquipmentLedger`（运行小时/启停次数/故障次数/保养倒计时），覆盖 PumpScada 台账能力。
3. **端到端打通测试**：`tests/DshUiClone.Tests/Core/EndToEndPumpScadaTests.cs`——以 PumpScada 需求文本走完整链路。

### 验收结果

- `dotnet build` → 0 警告 0 错误（7 个工程）。
- `dotnet test --filter EndToEndPumpScadaTests` → 5/5 通过：
  - 意图路由 → SCADA skill ✅
  - SCADA skill → AssemblySpec（覆盖 Modbus + 报警 + 趋势）✅
  - 装配校验（三插件 manifest + topic 契约连接校验）✅
  - 代码生成 ✅
  - 宿主加载三插件 ✅

### 复利验证（硬指标 2）

装配包沉淀机制已具备（`AssemblyProposal` + `AssemblySpec` 可复用）；「第 2 个同类项目 ≤ 首个 50% 时间」需更多真实项目验证，当前阶段以「链路打通 + 可复用装配描述」作为复利基础。

> 说明：PumpScada 的工艺仿真（水锤/管网停水/联锁）与班报统计属于设备控制/报表类，标注为二期；Modbus RTU、OPC UA、S7 协议驱动为插件扩展点。

---

## 遗留风险清单（诚实告知）

1. **代码生成的可编译性**——已用「声明式零逻辑 + 骨架强校验」收敛，但仍是最大风险，需阶段 2 的失败定位机制兜底。
2. **核心数据契约一旦定错，返工成本极高**——全项目真正的地基，需持续评审。
3. **视觉检测的 DAG 执行引擎**——二期工作量可能等于再造一个核心。
4. **私有 NuGet 源运维**——BaGet 虽轻，但仍是额外运维项。
5. **「科技感」不可量化**——已用「统一主题 + tokens + Agent 不碰 UI」保证稳定复现，但审美上限取决于设计资源投入。
6. **LLM 幻觉导致错误装配**——已用「强确认闸门 + 确认书 + LLM 不碰代码」缓解，但无法 100% 消除，需保留人工复核入口。

---

## 后续迭代范围（需求表述，非当前实现）

> 本节仅描述**后续要做的功能需求**，不包含当前版本的实现细节；具体设计在立项时再定。

### 迭代项：ScadaSkill 智能插件匹配与弹窗选择

**目标**：客户在 Agent 中输入需求后，系统根据需求**自动匹配**对应的插件或界面风格；当匹配结果存在多个候选、无法唯一确定、或需要客户拍板时，通过**弹窗界面**展示可选项，由客户选择并确认，再将结果落到装配方案。

**1. 触发条件**
- 客户在 Agent 对话中，经意图路由进入 SCADA 类 skill，并提交了需求；
- 当系统需要「确定用哪个插件 / 哪种界面风格」且无法从需求中唯一推断时，触发弹窗选择。

**2. 自动匹配的适用场景**
- 需求中能唯一确定插件（如明确提到「Modbus TCP」「西门子 S7」「OPC UA」）→ 自动匹配，不弹窗；
- 需求中能唯一确定界面风格（如明确提到「大屏」「看板」「浅色」）→ 自动应用，不弹窗。

**3. 弹窗选择的适用场景（无法唯一匹配或需确认）**
- 同一能力存在多个候选插件（如多种协议驱动都满足，但客户未明确协议）；
- 匹配置信度低于阈值，无法可靠推断；
- 涉及影响交付形态的关键选择（如界面风格、数据展示方式），需客户确认；
- 客户需求模糊或存在歧义，需要补充澄清。

**4. 候选项展示内容**
- 每个候选插件的：显示名、一句话能力说明、能力标签、来源（公共/私有源）、版本；
- 每个候选风格的：风格名称、预览缩略图/说明、适用场景。

**5. 确认后的处理方式**
- 客户选择后，将选定结果写入装配描述（`AssemblySpec`）或界面风格配置；
- 继续 skill 的剩余需求收集流程，最终生成装配方案确认书；
- 选择结果作为可复用资产沉淀（后续同类需求默认采用上次选择，减少重复确认）。

**6. 边界与优先级（后续立项时再细化）**
- 弹窗交互的 UI 形态（模态/内联）、候选排序规则、置信度阈值设定；
- 与「LLM 语义匹配」的衔接（当前版本为确定性关键词匹配）；
- 选择历史如何持久化、如何影响后续匹配。
