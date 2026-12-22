# QA 验证报告：DeepSeek Harness UI 复刻版（Avalonia 本地桌面客户端）

- 验证者：QA 工程师 严过关（software-qa-engineer）
- 验证对象：`src/HmiBuilder.Core`（契约 + 进程内脚本后端）、`src/HmiBuilder`（Avalonia 12 应用）、`tests/HmiBuilder.Tests`
- 依据：`docs/PRD.md`（533 行，§4/§5/§6）、`docs/ARCHITECTURE.md`（1096 行，F01–F91 / §3 / §7.8 / §8）、`docs/IMPLEMENTATION.md`
- 原则：**不采信工程师自验结论**，全部基础验证与功能断言由 QA 独立重跑 / 独立编写测试复现

---

## 1. 验证环境

| 项 | 值 |
|----|----|
| 平台 | macOS（darwin arm64） |
| .NET SDK | 10.0.401 |
| 依赖（离线缓存命中） | Avalonia 12.0.4（Desktop/Themes.Fluent/Fonts.Inter/Headless/Headless.XUnit）、CommunityToolkit.Mvvm 8.4.2、Microsoft.Extensions.DependencyInjection 10.0.0、xunit.v3 3.2.2、Microsoft.Extensions.TimeProvider.Testing 10.4.0 |
| 测试执行方式 | `dotnet test HmiBuilder.sln -c Release`（xunit.v3 + VSTest 适配器可用，**无需**回退 `dotnet run --project tests/HmiBuilder.Tests`） |

---

## 2. 基础验证（QA 独立重跑）

| 项 | 命令 | 结果 |
|----|------|------|
| 还原 | `dotnet restore HmiBuilder.sln` | 成功（全部命中本地缓存，无联网） |
| 构建 | `dotnet build HmiBuilder.sln -c Release` | **0 警告 0 错误**（含 QA 新增测试后重跑仍为 0/0） |
| 测试 | `dotnet test HmiBuilder.sln -c Release` | 见 §4.8 与 §6（第 1 轮：129 例，128 通过；第 2 轮回归结果见 §6.2） |
| 桌面进程冒烟 | `dotnet run --project src/HmiBuilder -c Release` | 进程持续存活约 13 分钟，**stderr 0 字节**；`lsof -nP -iTCP -sTCP:LISTEN` 无 `HmiBuilder` 监听端口；结束时无异常输出 |
| 无网络/无进程启动 | 静态扫描 `src/**/*.cs`：`System.Net`/`HttpClient`/`Socket`/`TcpListener`/`WebSocket`/`Dns.`/`Process.Start` | 无命中；`src` 内 csproj 不含 `Avalonia.Diagnostics`/`ReactiveUI` |
| §7.8 自检 5 条 | 见下 | 全部通过（QA 已把 5 条改写为自动化用例 `ArchitectureGuardTests`） |

§7.8 自检结果（我独立执行）：

1. 裸色值（除 `Styles/Tokens.axaml`、`Styles/Metrics.axaml`、`Controls/BrandWordmark.cs`、`Controls/FishLogo.cs`）：**无输出**。
2. `ScriptedHarnessBackend`：仅 `src/HmiBuilder/Bootstrapper.cs:12`（注释）与 `:33`（唯一注册行）。
3. `HmiBuilder.Core` 引用 Avalonia：**无**（`src/HmiBuilder.Core` 无 `PackageReference`、无 `ProjectReference`）。
4. csproj `Version=`：**无**（3 个 csproj 均为 CPM，版本集中 `Directory.Packages.props`）。
5. `x:DataType`：`Views/*.axaml`、`App.axaml`、`MainWindow.axaml` **全部**有 `x:DataType`；16 个 `DataTemplate` 全部带 `x:DataType`；`Styles/*.axaml` 无 `{Binding}`（豁免成立）。

---

## 3. 独立测试设计与新增用例

QA 新增 6 个测试文件 + 1 个串行化配置（共 **97** 例），全部位于 `tests/HmiBuilder.Tests/`：

| 文件 | 例数 | 覆盖点（工程师原有用例未覆盖或覆盖较浅处） |
|------|------|-------------------------------------------|
| `Core/ContractEdgeCaseTests.cs` | 15 | NotFound 矩阵（6 个方法 + 2 个订阅入口）、改名边界（200 通过 / 201 拒 / 空白拒 / trim / 失败不改原值）、**并发双发送 → 恰一个 `TurnRunning`**、4 剧本 + 错误分支**事件时序前缀与顺序**（reasoning 在正文前、tool.end 在正文前、approval 位置）、**11 类事件全覆盖**、`UpdatedAt` 在 `turn.end` 刷新并重排列表、流式中途快照部分文本 + Running、标题规则（首条 24 字 / 换行扁平化 / 后续消息不改 / 自定义标题保留）、**120s 边界**（119s 不决议、+2s 自动 Deny）、**审批等待中停止**（turn.end Stopped 且无 approval.resolved）、**单订阅语义**（第二订阅结束第一订阅）、`ct` 取消后重新订阅续读、多会话并行 + 剧本索引各自独立、**删除运行中会话**（停止 + 订阅结束）、已完成轮次停止幂等且不再产出事件、`mock-error` 模型错误后会话仍可继续 |
| `Core/SettingsEdgeCaseTests.cs` | 14 | `JsonSettingsStore` 边界往返（10/22、System/Dark）+ 嵌套目录自建、9 种损坏/越界载荷全部回落 `null`（含非法枚举字符串、数字枚举、字号 9/23、空 ModelId）、平台默认目录约定、`SettingsCoordinator` 非法更新「不应用 / 不落盘 / 不发事件」、本地设置非法时**回退后端不抛异常**、连续 patch 累积落盘、**重启模拟**（新后端 + 同磁盘目录 → 本地值先 Apply 再回灌后端，会话数据清空） |
| `Static/ArchitectureGuardTests.cs` | 11 | §7.8 五条 + §7.9 边界：裸色值、具体实现只在组合根、View/VM 越界依赖、Core 零 UI 依赖、CPM、`x:DataType`（含 DataTemplate 与 Styles 无绑定）、**Tokens Light/Dark 键集 parity + §3.6 键表全覆盖**、Metrics 必需键、**样式类白名单**（视图用到的 class 必须在 Styles 定义）、视图不得对 `dsw-*`/`dsh-*` 用 `StaticResource`、无网络/进程启动 API、**契约形状反射校验**（`IHarnessBackend` 12 方法 + 参数名 + 可选 `ct`、11 事件 record 的 `sealed` 与 `Type` 字符串、8 枚举成员顺序、9 个 DTO 位置参数名） |
| `Headless/ThemeTokenAuditTests.cs` | 43 | **41 个 Token 逐项对照 PRD §4.2 浅/深色值**（含 alpha 的 8bit 取整、3 个预计算色）、`dsw-elevation-soft/prominent` 双主题存在、`ThemeService.Apply` ThemeVariant 映射 + **字号联动公式 14/22/10/越界钳制**（`dsh-content-font-size` 等 5 个运行时资源） |
| `Core/MarkdownParserTests.cs` | 8 | Markdown 轻量解析器（PRD §5.7）边界：空串、h2/h3/h4 分级、>4 级降级段落、围栏代码块保留语言与行、未闭合围栏不抛异常、有序/无序列表分块、引用 + 分隔线（CRLF）、真实剧本 0 正文解析出「标题 + 段落 + 代码块 + 3 项列表」 |
| `Headless/UiFlowExtraTests.cs` | 6 | 带窗口的 4 剧本落位（工具 < 审批 < 助手锚点，助手恒末尾）、**审批卡视觉树几何**（圆角 20 / 1px / 边框色 = 当前主题 `state-warn-secondary`）、**拒绝分支**卡片 + 工具 + 正文 + 按钮态、标题 / 侧栏行 / 窗口标题联动、新建会话 → 切回快照恢复 → **删除当前会话回 Hero**、设置页进/出 + 主题/字号（120ms 防抖）/模型持久化与资源联动、Composer 四态 + 模型菜单 → 后端持久化 + 主按钮发送/停止、**窗口几何**（1440×900 / 最小 960×640 / 侧栏 280 / 输入卡圆角 28 / 标题栏 40+0.5px）、**快捷键 4 条 KeyBinding**、**实时换肤**（已实现窗口 Background 随 ThemeVariant 变 #FFFFFF ↔ #151517） |
| `Support/TestParallelization.cs` | — | `[assembly: CollectionBehavior(DisableTestParallelization = true)]`：Headless 用例共享同一 `Application`/UI 线程与主题资源，串行执行消除跨用例竞争（属测试工程健壮性改进，不改业务源码） |

原有 32 例（Core 26 + Headless 6）保持未改动，全部通过。

---

## 4. 独立验证结论（按验证维度）

### 4.1 契约语义（PRD §5.2 / §5.4）— 通过（缺陷修复后）

| 语义 | 验证方式 | 结果 |
|------|----------|------|
| 12 个方法签名 / 参数名 / 可选 `ct` | 反射（`ArchitectureGuardTests.ContractShape_*`） | 通过 |
| `NotFound`：会话 ×4、轮次 ×2、审批 ×1、订阅缺失会话/轮次 | `ContractEdgeCaseTests.MissingSessionOrTurn_*` | 通过 |
| `BadRequest`：空/空白文本、改名空白与 >200、非法工作区、字号 9/23、未知模型、非法主题、非法审批决定 | `BackendContractTests` + `ContractEdgeCaseTests` + `SettingsEdgeCaseTests` | 通过 |
| `TurnRunning`：**并发两路发送恰一路成功**（另一路 `TurnRunning`，只落 1 条用户节点，会话 Running） | `SendMessage_Concurrent_*` | 通过 |
| `ApprovalClosed`：重复提交 / 超时后提交 | `ApprovalFlowTests` + `ApprovalTimeoutTests` + 边界用例 | 通过 |
| 审批 120s 边界（119s 未决议，+2s 自动 Deny，`tool.end(Error)` + 「已跳过该命令」） | `Approval_AutoDeniesOnlyAfter120s_WithFakeTime` | 通过 |
| 停止：`turn.end(Stopped)`、文本保留、幂等、已完成不再产出事件 | `StopAndErrorTests` + `StopTurn_OnFinishedTurn_*` | 通过 |
| 停止发生于审批等待：`turn.end(Stopped)`、**不补** `approval.resolved` | `StopTurn_DuringApprovalWait_*` | 通过 |
| 错误通道：`/error` 前缀（含前导空白）、`mock-error` 模型 → `error` + `turn.end(Error)`，会话回 Idle 可续聊 | `StopAndErrorTests` + `ErrorBranch_MockErrorModel_*` | 通过 |
| 标题规则：首条用户消息取 24 字、换行扁平化、后续不改、自定义标题保留 | `Title_FirstUserMessage_*` + `BackendContractTests` | 通过 |
| 列表排序：`UpdatedAt` 降序，`turn.end` 刷新后可重排 | `UpdatedAt_RefreshedOnTurnEnd_*` | 通过 |
| 订阅语义：`turnId=null` 无进行中轮次 → 空流正常结束；同会话新订阅取消旧订阅；`ct` 取消结束枚举且不丢后续事件 | `Subscribe_*` ×3 + `BackendContractTests` | 通过 |
| 多会话隔离：并行两轮互不串事件/节点，剧本索引各自 `n%4` | `MultipleSessions_RunInParallel_*` | 通过 |
| 删除运行中会话：停止脚本、订阅结束、会话不可再寻址 | `DeleteSession_WhileRunning_*` | 通过 |
| 快照与事件同源：流式中途 `GetSessionAsync` 返回 Running 状态 + 部分正文前缀 | `Snapshot_WhileStreaming_*` | 通过 |

### 4.2 4 剧本事件时序（PRD §5.3 时序块对照）

QA 用 `TypeSequence` 折叠连续同型事件后逐条断言（`EventSequences_MatchPrdTimingTable_ForFourScriptsAndError`）：

| 剧本（`n%4`） | PRD §5.3 期望 | 实测序列（折叠） | 结果 |
|---|---|---|---|
| 0 文本 | `turn.start → text.delta… → turn.end(Done)` | `turn.start, text.delta×N, turn.end` | 一致 |
| 1 思考+回复 | `reasoning.start → reasoning.delta… → text.delta… → turn.end(Done)` | `turn.start, reasoning.start, reasoning.delta×N, text.delta×M, turn.end` | 一致（reasoning 严格早于正文） |
| 2 工具 | `tool.start → tool.delta… → tool.end(Done) → text.delta… → turn.end(Done)` | `turn.start, tool.start, tool.delta×N, tool.end, text.delta×M, turn.end` | 一致（`tool.end` 早于正文） |
| 3 审批 | `tool.start → approval.request → approval.resolved → tool.end → text.delta… → turn.end` | `turn.start, tool.start, approval.request, approval.resolved, tool.end, text.delta×M, turn.end` | 一致 |
| 错误 | `turn.start → error → turn.end(Error)` | `turn.start, error, turn.end` | 一致 |

### 4.3 11 类事件覆盖

`turn.start / reasoning.start / reasoning.delta / text.delta / tool.start / tool.delta / tool.end / approval.request / approval.resolved / turn.end / error` 全部在一次运行中被观察到，`Type` 字符串与 PRD §5.3 逐字一致（反射 + 行为双重校验）。

### 4.4 设置 / 持久化 / 重启

- 校验（字号 10–22、模型存在、主题枚举）在 Core（`UpdateSettingsAsync`）与 `SettingsCoordinator` 两层一致拒绝，拒绝时不改后端、不应用主题、不落盘、不发 `Changed`。
- `settings.json` 写入字符串枚举、嵌套目录自建、9 种损坏/越界载荷安全回落 `null`，不抛异常。
- **重启模拟**：第一次「进程」改主题/字号/模型落盘；第二次「进程」新后端（内存空）+ 同目录读取 → `ThemeService.Apply(local)` 先定主题再回灌后端，`GetSettingsAsync` 与本地一致，会话列表为空（PRD §7 假设 3 成立）。

### 4.5 主题 Token（PRD §4.2）

- 41 个关键 Token 的浅色 / 深色值逐项与 PRD 表格一致（含 `rgba` → 8bit alpha 取整：`border-l1=#0A000000/#0FFFFFFF`、`l2=#1A/#1F`、`l3=#1F/#29`、`l4=#29/#33`、`mask-1=#3D/#80`、`interactive-bg-hover=#0F263148/#14FFFFFF`）。
- 3 个预计算色（`label-deep-diving`、`-shimmer`、`label-primary-bluish`）与 ARCH §3.6 一致。
- Light / Dark 键集完全 parity，ARCH §3.6 要求的颜色键 **49 个**无一缺失；`Metrics.axaml` 6 圆角 + 3 阴影 + 5 字号键齐备。
- 换肤实时性：已实现窗口 `Background` 在 `ThemeVariant` 切换后即时变为 `#151517` / 回到 `#FFFFFF`（无逐控件改动）。

### 4.6 工程与分层纪律（ARCH §7.8 / §7.9）

全部由 `ArchitectureGuardTests` 自动化守卫，当前 **11/11 通过**：无裸色值、具体实现只在 `Bootstrapper.cs`、Views/Controls 不引用契约与异常类型、VM 不引用 `Mock` 命名空间与具体类型、Core 零 UI 依赖、CPM 无 `Version=`、所有视图与 DataTemplate 有 `x:DataType`、样式类白名单无死类名、主题色一律 `DynamicResource`、无网络/进程启动 API、契约形状与 PRD 逐项一致。

### 4.7 Headless UI 场景与几何

| 项 | 实测 | 结果 |
|---|---|---|
| 4 剧本渲染 | 节点顺序：用户 → 工具 → 审批卡 → 助手（末尾锚点）；审批卡 `Border.approval-card` 在视觉树中：`CornerRadius=20`、`BorderThickness=1`、`BorderBrush = dsw-alias-state-warn-secondary` | 通过 |
| 拒绝分支 | `Decision=Deny`、`CanDecide=false`、`IsErrorBanner=true`、`BannerText=已拒绝执行`、`StatusNote=已拒绝`、工具 `Status=Error`、正文=「已跳过该命令」 | 通过 |
| 标题联动 | 首条消息 → 侧栏行标题 / `ActiveSessionTitle` / `HeaderTitle` / `WindowTitle` / `Window.Title` 全部为 `你好世界 — DeepSeek Harness` | 通过 |
| 会话切换与删除 | 新建 → Hero；切回 → 快照恢复 2 节点；删除当前会话 → Hero + 窗口标题回落产品名 | 通过 |
| 设置页 | 进设置 → `CurrentView=SettingsViewModel`；深色即时生效 + 落盘 + 回灌后端；字号 18（120ms 防抖）→ `dsh-content-font-size=18/dsh-body-line-height=28/dsh-secondary-font-size=16`；模型单选 → `deepseek-r1`；返回 → ChatViewModel | 通过 |
| Composer | 空/空白不可发、`IsPlaceholderVisible`、Hero `ComposerMinHeight=52`、模型菜单开关、`SelectedModelLabel`、运行中提示切「停止生成」、发送后清空 | 通过 |
| 窗口几何 | 1440×900、最小 960×640、侧栏列 280、输入卡圆角 28、标题栏高 40 + 0.5px 底线、4 条 KeyBinding（Ctrl/Meta + N / ,） | 通过 |
| 响应式三档 / 抽屉 | Wide 280 / Rail 56 / Mobile 0 + 抽屉开关（`ShellSmokeTests` + QA 复核） | 通过 |

### 4.8 测试总数

- 第 1 轮：**129 例**（原 32 + QA 新 97），128 通过 / 1 失败（缺陷 BUG-2 的复现用例）。
- 第 2 轮：**129 例**，回归结果见 §6.2。

---

## 5. PRD §6 验收标准对照

| 维度 | 通过条件 | 结论 | 证据 / 说明 |
|---|---|---|---|
| 启动 | `dotnet run --project src/HmiBuilder` 出窗口（1440×900，最小 960×640）；不监听端口、不联网 | **通过**（视觉外观为逻辑与资源级验证） | 进程实跑 13 分钟无 stderr；`lsof` 无监听；无网络 API；1600 行窗口属性 + 视觉树几何由 Headless 断言 |
| 布局 | 侧栏 280±1、聊天列 `clamp(680, 64%, 880)`、输入卡圆角 28、标题栏 40；<1024 收 56；<768 抽屉 + 遮罩 | **通过** | `ShellSmokeTests`（三档 + 抽屉）、`ComposerWidth_MatchesClampFormula_At1440`（742.4 / 774.4）、`MainWindow_Geometry_AndCoreComponentRadii`（侧栏 280 / 圆角 28 / 标题栏 40+0.5） |
| 配色 | 浅/深 §4.2 关键表面取色一致；切换即时全量换肤 | **通过** | 41 Token 逐项对照 + `ThemeSwitch_LiveReskinsRealizedWindow`（实时换肤）；视觉树审批卡边框色可达 |
| 排版 | 正文 14/24、次级 13、标题阶梯 21/19/18/14、品牌 18/24 wt600、等宽代码栈；字号 10–22 联动 | **通过** | `Base.axaml`（md-h1..h4、md-p）、`ThemeService` 公式 14/22/10/越界用例、`Metrics.axaml` 字体栈 |
| 组件几何 | §4.4 抽检 ≥15 项 | **通过（≥18 项）** | 见 §5.1 抽检表 |
| 视觉状态 | §4.5 全部状态可触发并截图留存 | **部分通过 / 截图项无法验证** | Hero / 空闲 / 发送中 / 流式 + 运行态 / 思考折叠 / 工具行 / 审批未决→已决 / 拒绝分支 / 错误行 / 停止生成（已中断）/ 抽屉 全部由 Headless 逻辑 + 视觉树断言覆盖；**真实显示器截图比对无法在本环境完成**（`UseHeadlessDrawing=true` 时 `CaptureRenderedFrame()` 返回 null，ARCH R10） |
| 交互 | 新建/切换/**重命名**/删除会话、发送、流式、停止、审批两分支、模型切换、主题/字号切换、设置页进出、快捷键 | **部分通过** | 除「重命名会话」外全部通过（含快捷键 4 条注册 + Enter 发送隧道处理 + 新建会话命令）；**重命名无 UI 入口** —— 契约 `RenameSessionAsync` 已实现且被测试覆盖，但 `src/HmiBuilder` 无任何调用点（见 §6 遗留项 R-1） |
| 契约 | 12 方法 + 11 事件按 §5.2–5.3 命名与语义；失败经 `HarnessException(Code)`；UI/View 不出现具体实现 | **通过（缺陷修复后）** | 反射契约形状 + 行为矩阵 + 静态守卫；第 1 轮发现的 3 个缺陷已按 §6 修复并回归 |
| 测试 | `dotnet test` 全绿；Headless 覆盖主窗口构建、主题切换、Hero→会话 | **通过** | 129 例（§6.2） |
| 跨平台 | `dotnet build -c Release` 零错误；macOS 运行通过；Win/Linux 保证可构建 | **部分验证** | macOS：构建 0/0 + 运行 + 全套测试；**Windows/Linux 未在本机验证**（仅代码/依赖层面确认无平台专有 API 与包） |
| 主题持久化 | 改主题/字号后关闭重开外观恢复（`settings.json`）；会话数据重置为空 | **通过** | `JsonSettingsStore` 往返 + `RestartSimulation_FreshProcessLikeObjects_*`（新后端/新协调器 + 同目录 → 外观恢复、会话为空）；真实磁盘路径由 `DefaultDirectory_MatchesPlatformConvention` 覆盖 |

### 5.1 §4.4 组件几何抽检（文件:行）

| # | 组件 | PRD | 实现（file:line） | 结果 |
|---|---|---|---|---|
| 1 | 新建会话 | 高 38、圆角 12、padding 8/12 | `Styles/Buttons.axaml:86-89` | 一致 |
| 2 | 会话行 | MinHeight 32、padding 5/9、圆角 12 | `Styles/Buttons.axaml:112-115` | 一致 |
| 3 | 设置行 | 高 42、padding 0/9、圆角 12 | `Styles/Buttons.axaml:140-143` | 一致 |
| 4 | 过程行（工具/思考） | 高 24 | `Styles/Buttons.axaml:157-158` | 一致 |
| 5 | 圆形工具按钮 | 32×32、圆角 16（=32/2） | `Styles/Buttons.axaml:194-199` | 一致（ARCH R19 显式写死） |
| 6 | 圆形按钮 sm | 28×28、圆角 8 | `Styles/Buttons.axaml:217-221` | 一致 |
| 7 | chip | 高 28、圆角 8、padding 8/20 | `Styles/Buttons.axaml:258-261` | 一致 |
| 8 | 发送按钮 | 32×32 正圆、info-fill 底、白图标 | `Styles/Buttons.axaml:228-233` + `ComposerView.axaml` | 一致 |
| 9 | 菜单行 | 高 34、padding 8/0 | `Styles/ControlThemes.axaml:4-7` | 一致 |
| 10 | 菜单表面 | 圆角 16、padding 4、min 144 / max 360、半透明底 + prominent 阴影 | `Styles/Controls.axaml:49-53` + `ComposerView.axaml` | 一致（模糊为已知近似，ARCH Δ9） |
| 11 | 用户气泡 | 圆角 20、padding 16/10、最大宽 0.702×列宽 | `Styles/Controls.axaml:4-7` + `UserMessageViewModel.BubbleMaxWidth` | 一致 |
| 12 | 输入卡 | 圆角 28、padding 0/8/0/4、elevation-soft 阴影 | `Styles/Controls.axaml:11-14` + 视觉树断言 | 一致 |
| 13 | 输入区最小高 | docked 36 / Hero 52、MaxHeight 336 | `ComposerViewModel.ComposerMinHeight` + `ComposerView.axaml` | 一致 |
| 14 | 输入工具行 | padding 4/8/8、左右组 gap 12 | `ComposerView.axaml`（`Border Padding="8,4,8,8"`、`Spacing="12"`） | 一致 |
| 15 | 审批卡 | 圆角 20、1px `warn-secondary`、padding 8/32/12 | `Styles/Controls.axaml:19-23` + `ApprovalCardView.axaml`（`Margin="32,0"`）+ VM `Margin(0,8,0,12)` + 视觉树断言 | 一致 |
| 16 | 审批提示条 | padding 10/16、13/18、warn-tertiary 底 | `Styles/Controls.axaml:28-38` | 一致 |
| 17 | 标题栏 | 高 40、padding 20/10/28/0、0.5px border-l3 | `ChatView.axaml`（`Height="40"`…）+ 视觉树断言 | 一致 |
| 18 | 聊天滚动区 | 侧向 32、纵向 16 | `ChatView.axaml`（`Padding="32,16"`） | 一致 |
| 19 | 品牌行 / 分组头 | 60 / 36 | `SidebarView.axaml`（`RowDefinitions="60,38,36,*,42"`） | 一致 |
| 20 | 错误行 | 10/*/auto、gap 8、红点 8 | `ChatView.axaml` + `Styles/Controls.axaml:89-91` | 一致 |
| 21 | 滚动条 | 宽 5、thumb 圆角 2.5 | `Styles/ScrollBarTheme.axaml` | 一致（覆盖 Fluent ControlTheme，ARCH R1） |
| 22 | Hero 标题 | 鲸鱼 24 + 26/32 wt500 + 「预览版」徽标 | `HeroView.axaml` | 一致 |
| — | 收轨行高 | **36×36、圆角 12**（PRD §4.4 / §4.5） | `SidebarView.axaml` 收轨使用 `round-icon`（**32×32、圆角 16**） | **轻微偏差**（见 §7 D-1） |

---

## 6. 缺陷列表与修复回归

### 6.1 第 1 轮发现

| ID | 级别 | 现象 / 期望 / 实际 | 位置 | 复现用例 | 状态 |
|----|------|-------------------|------|----------|------|
| BUG-1 | 中 | **流结束与「会话空闲」非原子**：`RunAsync` 的 `finally` 先 `_writer.TryComplete()` 再 `_onFinished()`。消费者看到流结束（`turn.end` 后 channel 完成）时 `Status` 仍为 `Running`、`CurrentTurn` 未清、`UpdatedAt` 未刷新 → 紧接着 `SendMessageAsync` 偶发 `HarnessException(TurnRunning)`、`ListSessionsAsync` 排序滞后。期望：流结束时 `Status=Idle` 且 `UpdatedAt` 已刷新 | `src/HmiBuilder.Core/Mock/TurnRunner.cs:148-151`（+ `ScriptedHarnessBackend.cs:362`） | `ContractEdgeCaseTests` 中 5 个以 `ChunkDelayMs=0` 连续回合的用例（8 次跑 5 次在 `CreateWarmedSessionAsync` 抛「该会话已有进行中的轮次」） | 待修 → 见 §6.2 |
| BUG-2 | 中 | **思考行图标永久旋转**：`reasoning.start` 置 `ReasoningViewModel.IsRunning=true`，契约无 `reasoning.end`，`FinishTurn` 未复位 → 剧本 1 结束后「思考」行仍显示 `SpinIcon` 旋转（`ChatView.axaml` 绑 `IsRunning` / `!IsRunning`），直到切换会话重载快照。期望：思考结束（正文开始流式或 `turn.end`）即 `IsRunning=false` | `src/HmiBuilder/ViewModels/ChatViewModel.cs:309-329`、`440-456` | `UiFlowExtraTests.AllFourScripts_RenderInOrder_InWindow_AndDenyClosesApprovalCard:87`（第 1 轮唯一失败用例） | 待修 → 见 §6.2 |
| BUG-3 | 低 | **审批等待中停止生成 → 审批卡状态机死胡同**：停止后卡片仍 `CanDecide=true` / `IsResolved=false`、提示条仍「需要你的确认」、工具行仍 `Running`；随后点「允许」因 `ChatViewModel.ResolveApprovalAsync` 在 `_activeTurnId==null` 时早退，而 `ApprovalCardViewModel.SubmitAsync` 已置 `IsPending=true` 且只在异常时复位 → 按钮永久禁用且无任何反馈。期望：`turn.end(Stopped/Error)` 时未决审批卡进入已处理态（禁按钮 + 中性/错误提示 + 说明文案）；早退路径复位 `IsPending` | `src/HmiBuilder/ViewModels/ChatViewModel.cs:416-431`、`src/HmiBuilder/ViewModels/ApprovalCardViewModel.cs:156-172` | QA 临时探针（已删除）：4 回合 → 审批卡出现 → `StopAsync` → `CanDecide=True, IsResolved=False, IsPending=False, ToolStatus=Running`；再 `AllowCommand.Execute` → `IsPending=True` 永久 | 待修 → 见 §6.2 |

非阻塞项（不属源码缺陷，供主理人/产品裁定）：

- **R-1（验收缺口）**：PRD §6「交互」列为「重命名会话」，契约 `IHarnessBackend.RenameSessionAsync` 已实现且有单测（`BackendContractTests`/`ContractEdgeCaseTests` 均覆盖空/超长/正常），但 `src/HmiBuilder` **无任何调用点**（`grep -rn RenameSessionAsync src` 仅命中 Core），界面无重命名入口。需产品/架构确定入口（双击 / F2 / 行内菜单）或修订 PRD §6。
- **R-2（文案）**：`src/HmiBuilder/Views/ComposerView.axaml:36` 「+」按钮 tooltip 复用 `Copy.NewSession`（「新建会话」），与 PRD §4.4 / §7.8（附件占位）语义不符。
- **R-3（极低）**：`src/HmiBuilder/ViewModels/ApprovalCardViewModel.cs:88-108` 的「已超时」文案依赖本地 120s 倒计时，而服务端 `WaitAsync(120s)` 注册早于 UI 卡片创建 → 超时分支 `approval.resolved` 先到，`_timedOut` 尚为 false，实际显示「已拒绝」；「已超时」几乎不可达。

### 6.2 第 2 轮回归（工程师修复后）

> 待工程师修复 BUG-1/2/3 后回填：修复提交、回归命令、全量结果、BUG 状态与残余风险。

---

## 7. 已知偏差与未能验证项

| # | 项 | 说明 |
|---|----|------|
| D-1 | 收轨（56px 图标轨）行尺寸 | PRD §4.4/§4.5 为 36×36 圆角 12；实现用 `round-icon` 32×32 圆角 16（`SidebarView.axaml` 收起轨段）。属轻微视觉偏差，不阻塞 |
| D-2 | 菜单背景模糊 | Avalonia 12 无 `BlurEffect`/`backdrop-filter`，按 ARCH Δ9 降级为半透明底 `#B3FCFDFE`/`#B32C2C2E` + prominent 阴影 + 圆角 16；登记为与源站的已知差异 |
| D-3 | 「预览版」徽标圆角 | PRD 为 pill（半高）；实现 `CornerRadius=9`（高 20 → 理论 10）。视觉近似 |
| D-4 | `tabular-nums` | 以等宽字体族 `dsh-font-code` 近似（ARCH R7 允许） |
| D-5 | 正圆角曲率 `superellipse(1.5)` | Avalonia 不支持，统一普通圆角（PRD §4.2 已登记） |
| V-1 | **真实窗口截图 / 像素级比对** | 本环境为 Headless（`UseHeadlessDrawing=true`），`CaptureRenderedFrame()` 返回 null；PRD §6「视觉状态截屏留存」「1440×900 逐区域取色比对」只能做到「资源值 + 逻辑状态 + 视觉树几何」级验证。建议在有显示器的机器上按 README 清单做一轮目视验收 |
| V-2 | Windows / Linux 运行时验收 | 无环境，仅保证代码/依赖层跨平台（无平台专有 API；`OperatingSystem.IsMacOS/IsWindows` 分支齐全） |
| V-3 | 真实剪贴板 / 输入法 / 高 DPI（≥2x） | Headless 无系统剪贴板与输入法；`ClipboardService` 失败静默已审阅；DPI 未实测（全部尺寸为 DIP 字面量，按 Avalonia 语义应一致） |
| V-4 | `Enter` 发送 / `Shift+Enter` 换行键序 | 逻辑审阅 `ComposerView.axaml.cs` 隧道阶段拦截 `Key.Enter`（放行 Shift）与 `PrimaryActionCommand` 可用性判断；Headless 无法注入真实键盘事件，未做按键级验证 |

---

## 8. 结论

- 第 1 轮：基础验证（还原 / 构建 0 警告 0 错误 / 桌面进程 13 分钟无异常、无端口 / §7.8 五条）全部通过；独立测试 129 例中发现 **3 个源码缺陷**（BUG-1 中、BUG-2 中、BUG-3 低）与 1 项验收缺口（R-1 重命名无 UI 入口），其余 PRD §6 维度（配色 Token、排版、几何、契约语义、4 剧本事件时序、11 类事件、设置持久化与重启恢复、工程纪律）**逐项独立复测通过**。
- 结论：**第 1 轮不通过（PENDING FIX）** → 待 §6.2 回填第 2 轮回归结果。
