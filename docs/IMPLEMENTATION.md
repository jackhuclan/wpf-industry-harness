# 实现说明与自验记录（T01–T05）

- 实现者：工程师 寇豆码（software-engineer）
- 依据：`docs/PRD.md`（533 行）、`docs/ARCHITECTURE.md`（1096 行，F01–F91）
- 交付：`HmiBuilder.sln`（`src/HmiBuilder.Core`、`src/HmiBuilder`、`tests/HmiBuilder.Tests`）

## 1. 文件交付

- 根级：`HmiBuilder.sln`、`Directory.Build.props`、`Directory.Packages.props`、`nuget.config`、`.editorconfig`、`.gitignore`、`README.md`
- Core（F11–F22）：`HmiBuilder.Core.csproj`、`Models/{HarnessEnums,Dtos}.cs`、`Events/BackendEvent.cs`、`Errors/HarnessException.cs`、`Abstractions/IHarnessBackend.cs`、`Mock/{ScriptedBackendOptions,MockSeed,SessionState,TurnRunner,MockScripts,ScriptedHarnessBackend}.cs`
- App（F23–F79）：`HmiBuilder.csproj`、`Program.cs`、`App.axaml(.cs)`、`MainWindow.axaml(.cs)`、`Bootstrapper.cs`、`Services/*`（Copy、IThemeService/ThemeService、ISettingsStore/JsonSettingsStore、IClipboardService/ClipboardService、SettingsCoordinator）、`ViewModels/*`（16 个文件）、`Views/*`（7 组 axaml + code-behind）、`Controls/{BrandWordmark,FishLogo,SpinIcon,MarkdownPresenter}.cs`、`Markdown/{MarkdownBlock,MarkdownParser}.cs`、`Styles/{Tokens,Metrics,Icons,Base,Buttons,Controls,ControlThemes,ScrollBarTheme}.axaml`
- Tests（F80–F91）：`HmiBuilder.Tests.csproj`、`TestAppBuilder.cs`、`Support/{EventCollector,TestDoubles}.cs`、`Core/{BackendContractTests,ScriptedTurnTests,ApprovalFlowTests,ApprovalTimeoutTests,StopAndErrorTests,SettingsCoordinatorTests}.cs`、`Headless/{ShellSmokeTests,ChatFlowSmokeTests}.cs`

合计 91 个架构文件 + 1 个补充文件 `ViewModels/ModelOptionViewModel.cs`（模型菜单 / 设置页模型选项子项 VM，自带 `SelectCommand`，避免 `$parent[UserControl]` 反向取上下文，满足 §7.3）。

## 2. 自验结果

| 项 | 命令 | 结果 |
|----|------|------|
| 还原 | `dotnet restore HmiBuilder.sln` | 成功（全部命中本地缓存，Avalonia 12.0.4 全家族 / CommunityToolkit.Mvvm 8.4.2 / MS.DI 10.0.0 / xunit.v3 3.2.2 / TimeProvider.Testing 10.4.0） |
| 构建 | `dotnet build HmiBuilder.sln -c Release` | **0 警告 0 错误** |
| 测试 | `dotnet test HmiBuilder.sln -c Release` | **32/32 通过**（Core 26 + Headless 6；约 0.6s） |
| 运行冒烟 | `dotnet run --project src/HmiBuilder -c Release` | 窗口进程启动并稳定运行 16s 无 stderr / 异常（随后手动结束进程） |

### §7.8 自检命令

1. 颜色字面量：`grep -rnE "#[0-9A-Fa-f]{3,8}\b|rgba?\(" src/HmiBuilder --include=*.axaml --include=*.cs | grep -v Tokens | grep -v Metrics | grep -v BrandWordmark.cs | grep -v FishLogo.cs` → **无输出**（`Tests` 与全部样式外文件无裸色值；唯一颜色定义处为 `Styles/Tokens.axaml`）。
2. `ScriptedHarnessBackend` 出现处：仅 `Bootstrapper.cs`（注释 + 唯一注册行）。
3. Core 引用 Avalonia：源码（`src/HmiBuilder.Core/**/*.cs`、`*.csproj`）**无引用**；仅 `obj/` 还原产物含包名（构建生成文件，非源码）。
4. csproj `Version=`：`grep -rn "Version=" src tests --include=*.csproj` → **无输出**（版本集中在 `Directory.Packages.props` / `Directory.Build.props`）。
5. `x:DataType` / `x:CompileBindings`：所有 `Views/*.axaml`（及 `App.axaml`、`MainWindow.axaml`）均有 `x:DataType`；仅 `Styles/*.axaml`（ResourceDictionary / Styles 资源文件，不含数据上下文绑定）无 `x:DataType`，属预期豁免。

## 3. 关键实现说明

- **Core 契约**：`shared` DTO / 11 类事件 / `HarnessException` / `IHarnessBackend` 逐字按 PRD §5.1–5.4；`ScriptedHarnessBackend` 内存字典 + `Channel<BackendEvent>`（unbounded）+ `TurnRunner` 4 剧本（`n % 4`）+ 分块器（`Random(1234)`，2–6 字）；错误分支 `/error` 前缀或 `mock-error`；审批 `WaitAsync(ApprovalTimeout, TimeProvider, stopCt)`（先注册计时器再广播 `approval.request`，避免 `FakeTimeProvider.Advance` 竞态）；重复提交 `ApprovalClosed`、未知审批 `NotFound`；`StopTurnAsync` 幂等。
- **主题**：`Styles/Tokens.axaml` 用 `ThemeDictionaries`（Light/Dark）定义全部 `dsw-*` 画刷（含 3 个预计算色、`dsw-menu-surface`、`dsw-elevation-soft/prominent` 阴影）；`ThemeService.Apply` 写 `RequestedThemeVariant` 与 5 个字号资源（C# 公式替代 CSS calc）。
- **MVVM**：CommunityToolkit.Mvvm 源生成器；`ChatViewModel` 事件泵在 UI 线程启动，`Dispatcher.UIThread.Post(() => ApplyEvent(evt))` FIFO 保序；`ApplyEvent` 维护锚点插入（reasoning / tool / approval 插到助手锚点之前）、`IsLatest`、停止后 `IsInterrupted`；`GetSessionAsync` 快照与节点 VM 双向同源。
- **列宽 / 滚动**：`ChatView.SizeChanged` → `SetColumnWidth(w)` → `ContentWidth = Min(Clamp(0.64w, 680, 880), w-64)`、`ComposerWidth = Min(ContentWidth+32, w-32)`（1440 窗口减去 280 侧栏 → 742.4 / 774.4，含 Headless 断言）；`ScrollChanged` 距底 ≤48px 时 `ScrollToEnd`（`DispatcherPriority.Background`）。
- **审批卡**：`ApprovalCardViewModel` 1s `DispatcherTimer` 更新「拒绝 (Ns)」；到 0 只禁用按钮（`CanDecide=false`），最终状态以服务端 `approval.resolved` 为准（`_timedOut` 用于文案「已超时」）。
- **输入卡**：Fluent `TextBox` + `Classes="composer-input"`（透明底、去边框、`AcceptsReturn` / `Wrap`、`MaxHeight=336`、最小高 36/52），占位文案独立 `TextBlock`（`label-caption`）；`Enter` 发送 / `Shift+Enter` 换行由 `ComposerView` 隧道 `KeyDown` 处理；模型 `Popup`（`IsLightDismissEnabled`、`Placement=BottomEdgeAlignedRight`）半透明表面 + 阴影 + `MenuRowTheme`。
- **Markdown**：`MarkdownParser` 纯函数（围栏代码块 / 标题 / 列表 / 引用 / 分隔线 / 段落）；`MarkdownPresenter`（`StackPanel` 派生）`Text` 变化 50ms 合并重建；行内 `**粗体**` / `*斜体*` / `` `行内码` ``；颜色/字号全部走样式类（`md-*` 在 `Base.axaml`，`DynamicResource`）。
- **品牌**：`FishLogo` / `BrandWordmark` 为 `Control + Render(DrawingContext)`，路径数据脚本化复制自 `/tmp/_dsh_src`（MIT 署名注释），`Foreground` / `BadgeGlyphBrush` 由 `{DynamicResource}` 注入，支持深浅主题；鲸鱼绘制保留源 `clipPath` 区域（`PushClip`）。
- **设置**：`JsonSettingsStore`（平台路径 + `System.Text.Json` + 容错）、`SettingsCoordinator`（校验→后端→`ThemeService.Apply`→落盘→`Changed`）、`SettingsViewModel` 字号 120ms 防抖、`ShellViewModel` 启动顺序（先读本地并 `Apply` → 建窗 → `InitializeAsync` 回灌后端）。

## 4. 偏离与说明

| # | 项 | 说明 |
|---|----|------|
| 1 | +1 文件 `ViewModels/ModelOptionViewModel.cs` | 模型菜单与设置页模型单选共用子项 VM（自带 `SelectCommand`），规避 §7.3 禁止的 `$parent[UserControl]` 反向绑定；`ComposerViewModel`/`SettingsViewModel` 仍保留 `Models`/`SelectModelCommand`。 |
| 2 | `ComposerViewModel` 由 `ChatViewModel` 内部创建并暴露 `Chat.Composer` | 避免「Composer 需回调 Chat 的发送/停止」与 DI 循环；`Bootstrapper` 仍注册 `ChatViewModel` 单例，`Composer` 通过 `ChatViewModel` 唯一实例共享。 |
| 3 | `ShellViewModel` 构造参数增加可选 `ISettingsStore? store = null` | 用于 `InitializeAsync` 读取本地设置回灌后端（§1.4 步骤 2–3）；默认参数保持兼容文档构造签名。 |
| 4 | `JsonSettingsStore(string? directory = null)` 可选目录参数 | 便于单测临时目录往返；生产用平台默认目录。 |
| 5 | `Grid` / `StackPanel` 无 `Padding` | Avalonia 12 中二者无 `Padding` 属性，等价内距用包裹 `Border Padding=…` 实现（视觉一致，非设计偏离）。 |
| 6 | `MarkdownPresenter` 行内代码字体 | 用静态 `FontFamily` 常量（等价 `dsh-font-code` 栈）赋给 `Run`，代码块字体仍走 `{DynamicResource dsh-font-code}`。 |
| 7 | `ControlTheme` 菜单项放 `Styles/ControlThemes.axaml` | 资源字典形式（`MenuRowTheme`）；`Controls.axaml` 负责类样式（含 `Button.option`、`Button.new-session`、`Button.settings-row` 等已在 `Buttons.axaml` 定义的白名单类）。 |
| 8 | `ScrollBarTheme.axaml` 自定义 `ControlTheme` | 5px 宽、thumb 圆角 2.5、`scrollbar-bg-l1` → hover `scrollbar-hover-l1`；仅竖滚动条场景验证（横向滚动均禁用）。 |
| 9 | 审批超时用例的时序 | 为保证 `FakeTimeProvider.Advance` 确定性，`TurnRunner` 在广播 `approval.request` **之前**注册 `WaitAsync(timeout, timeProvider, ct)` 计时器。 |
| 10 | 停止后锚点 | `turn.end(Stopped)` 时给最后一个助手锚点置 `IsInterrupted`；已生成文本保留（节点不删除），与 PRD §4.5 一致。 |
| 11 | xunit 栈 | 采用 xunit.v3 3.2.2（`Avalonia.Headless.XUnit 12.0.4` 硬依赖），测试工程 `OutputType=Exe`；`dotnet test` 与 `dotnet run --project tests/HmiBuilder.Tests` 均可执行（本机用前者）。 |
| 12 | 测试工程 `NoWarn xUnit1051` | 仅屏蔽 xunit 分析器对「未传 `TestContext.Current.CancellationToken`」的提示，不影响断言与覆盖。 |

## 5. 增量修复（侧栏展开 Bug + Hero 对齐官方截图）

### 5.1 侧栏收起后无法展开（根因与修复）
- 根因：`SidebarView.axaml` 的「收起」按钮只存在于展开态分支（且 rail 分支无任何展开入口）；`ShellView.axaml` 的浮动打开按钮仅 `IsMobile` 显示；`ShellViewModel.ToggleSidebar()` 虽可逆但 rail 态无 UI 触发。
- 修复：在 `SidebarView.axaml` rail 分支（`IsVisible="{Binding IsRail}"`）顶部新增 `Button Classes="round-icon"`，`Command="{Binding CollapseSidebarCommand}"`（→ `CollapseRequested` → `ShellViewModel.ToggleSidebar` 反转回 280），`ToolTip.Tip` 绑定 `Copy.OpenSidebar`，图标 `icon-panel-left`。未引入新状态源，`OnWindowWidthChanged` 三档与抽屉逻辑不变。
- 回归测试：`tests/HmiBuilder.Tests/Headless/SidebarExpandRegressionTests.cs`（2 用例）：1440 宽 `ToggleSidebarCommand` 收轨（IsRail/Sidebar.IsRail/SidebarWidth=56）→ 视觉树唯一可见且 `Command == Sidebar.CollapseSidebarCommand` 的按钮 → 执行后回到 280 展开态；1000 宽自动 rail 同样可展开。

### 5.2 Hero / 输入卡对齐官方截图
- `HeroView.axaml`：FishLogo → 34×25.02；删除 360 宽 `workspace-row`，改为与输入卡等宽（`Width=ComposerWidth`）且内容左对齐的 chip 行：`hero-workspace-chip`（`icon-folder`16 + 工作区名 + chevron12，label-primary）与 `hero-preset-chip`（`icon-agent-preset`16 + 「标准模式」+ chevron12，label-secondary），均静态无 Command。
- `DeepSeekOptions`：工作区名 `工作区` → `默认工作区`；模型显示名 → `DeepSeek-V4.1-Flash` / `DeepSeek-V4-Pro`（Id 仍 `deepseek-v3` / `deepseek-r1`，API 映射不变）；`MockSeed` 同步模型显示名，`MockSeed.Workspaces` 保持 `工作区`（契约测试断言）。
- `Copy`：`PlaceholderHero` / `PlaceholderDocked` 单行中文逗号；新增 `PermissionLabel=工作区内修改`、`AgentPresetLabel=标准模式`、`ModelEffort=High`、`InputCommandsTip=添加文件或调用指令`（源 locale `input.commands`）。
- `ComposerView.axaml` + `ComposerViewModel` + `Icons.axaml` + `Styles`：`+` 按钮 tooltip 改为 `InputCommandsTip`；左下模式 chip 换成 `permission-chip`（`icon-permission-workspace-write` 取源 `PermissionIcon.tsx` WorkspaceWriteArtwork 三 path 合一，描边 1.3 +「工作区内修改」+ chevron）；右下新增 `context-pill`「1214」（`ComposerViewModel.ContextTokensText`，设计基线，可后接真实 usage）；模型 chip 改为官方 trigger 样式（`Button.chip` padding 8,0,4,0 / wt400 / label-secondary），后接 `High`（caption 色）与 chevron（caption 色）。新增图标 `icon-agent-preset`（源 `agent-preset-outline` 简化描边版）与 `icon-permission-workspace-write`。
- 同步更新断言：`UiFlowExtraTests` 模型显示名 → `DeepSeek-V4-Pro`。
- 自验：`dotnet build HmiBuilder.sln -c Release` → 0 警告 0 错误；`dotnet test HmiBuilder.sln -c Release` → **137/137 通过**（原 135 + 新增 2）；静态守卫（裸色值 / 样式类白名单 / 编译绑定 / 契约形状）全绿。

## 6. 对话区元信息、操作反馈与 token 用量

- Core 契约（向后兼容）：`TokenUsageDto(InputTokens, OutputTokens, TotalTokens)`；`TurnEndEvent(..., TokenUsageDto? Usage = null)`；`ChatNodeDto` 新增可选 `Usage` / `DurationMs`（仅助手正文节点）；新增 `Core/DeepSeek/TokenEstimator.Estimate(text)`（CJK≈1 字/token、其余 4 字符/token，向上取整，空串 0）。
- DeepSeekTurnRunner：`ProcessUpdate` 新增 `UsageContent` 分支，缓存 `Details.InputTokenCount/OutputTokenCount/TotalTokenCount`；同时累积 prompt（`BuildHistory` 文本）与输出（正文 + 思考增量）用于兜底估算；`EmitTurnEnd` 统一解析 usage（优先真实，否则估算）→ 更新助手节点 `Status/Usage/DurationMs` 快照 + 广播带 usage 的 `turn.end`。
- Scripted TurnRunner：`EmitTurnEnd` 遍历会话节点（用户文本 → 输入，当前助手文本 → 输出）用 `TokenEstimator` 估算 usage，同样回写助手节点快照。
- VM：`ChatNodeViewModel.TimeText`（本地 HH:mm）；`UserMessageViewModel` 新增 `CopyCommand` + `IsCopied`（1.5s 自动复位）；`AssistantMessageViewModel` 新增 `StatusText/HasStatus/UsageText/HasUsage/UsageDetailTip/IsCopied/IsLiked/IsDisliked`、`CopyCommand`、`ToggleLikeCommand`/`ToggleDislikeCommand`（互斥）、`ApplyCompletion`（Done/Stopped/Error + 秒数取整）、`ApplySnapshotState`（快照恢复状态行/用量）、`FormatCount`（≥1000 → 18.1K）；`ChatViewModel.FinishTurn` 调 `ApplyCompletion`，快照恢复调 `ApplySnapshotState`，用户 VM 注入 `CopyTextAsync`。
- View/样式：`ChatView.axaml` 用户气泡下右对齐元信息行（时间 + copy + 已复制）；助手模板改为 状态行（用时 + chevron）+ 1px `border-l1` 分隔线 + Markdown + 已中断标记 + 底栏（copy/👍/👎/share/用量胶囊/时间）；新增 `Button.footer-icon`（24×24/圆角 6/hover 交互底/active business-primary，定义于 `Styles/Buttons.axaml`）与图标 `icon-thumb-up`、`icon-thumb-down`、`icon-share`、`icon-usage`；移除旧 `msg-actions`（copy/retry）块；`RetryCommand` 保留兼容。

## 7. 技能管理能力（统一目录 + 动态发现/解析/校验/加载）

新增 `HmiBuilder.Core/Skills/` 命名空间（`HmiBuilder.Core.Skills`），为 `src/HmiBuilder/skills/` 下的技能定义提供统一管理机制，并把原 `Hmi/Skills/` 的 `IDomainSkill` 领域技能（`AssemblyProposal.cs`/`DomainSkill.cs`/`ScadaSkill.cs`）物理合并进同一目录，形成 8 个文件的统一 C# 技能管理目录。

- **文件交付**（5 个）：
  - `SkillMetadata.cs` —— `SkillMetadata`（名/描述/来源/路径）与 `SkillSource`（Definition / Coded）枚举，两类技能统一归一化。
  - `SkillFrontMatterParser.cs` —— 解析 SKILL.md 的 YAML frontmatter（`name`/`description`），零外部依赖（手写平铺 `key: value` 解析，支持引号/CRLF/未知字段容忍）。
  - `SkillValidator.cs` —— 校验技能名（kebab-case：小写字母/数字/`-`/`.`）与描述（必填），纯函数可独立测试。
  - `SkillDiscoverer.cs` —— 扫描 skills 目录，逐子目录发现技能；无 SKILL.md、frontmatter 非法、名字/描述非法的技能被跳过并记录 `SkillDiscoveryError`（不静默丢弃、不拖垮整次扫描）。
  - `SkillCatalog.cs` —— 统一技能目录，聚合目录定义型 + 代码型（`IDomainSkill`），同名去重（定义型优先），提供 `Find`/`Search`/`All`/`BySource` 查询。
- **核心原则**：技能列表完全由磁盘目录决定，**无硬编码**；新增/删除/更新技能无需改核心代码，下次 `Discover`/`Search` 即生效。
- **测试**：`tests/HmiBuilder.Tests/Core/SkillCatalogTests.cs`（33 用例）覆盖 frontmatter 解析、校验边界、发现（含无效跳过）、目录不存在、稳定排序、统一目录合并/去重/检索、以及动态增删改（目录变更）场景。
- **自验**：`dotnet build HmiBuilder.slnx -c Release` → 0 警告 0 错误；`dotnet test HmiBuilder.slnx -c Release` → **286/286 通过**（原 253 + 新增 33）。
