# 系统架构设计：DeepSeek Harness UI 复刻版（Avalonia 本地桌面客户端）

- 作者：架构师 高见远（software-architect）
- 输入：`docs/PRD.md`（533 行；§4 UI 规格、§5 `IHarnessBackend` 契约、§5.7 CSS→Avalonia 映射、§6 验收）
- 技术栈：**.NET 10 / C# / Avalonia 12.0.4 / CommunityToolkit.Mvvm 8.4.2**；测试 xunit.v3 3.2.2 + Avalonia.Headless.XUnit 12.0.4
- 交付形态：单进程、单窗口、**无 WebView、无端口、无网络**的跨平台桌面客户端
- 配套图：`docs/class-diagram.mermaid`、`docs/sequence-diagram.mermaid`
- 目标：**界面相似度优先 + 基础交互闭环可用 + 前后端连接点清晰（`IHarnessBackend`）**
- 旧 Web 版架构已归档至 `docs/archive/ARCHITECTURE-web-superseded.md`（仅存档，勿照其实现）

> ⚠️ 本文档的**版本纠正**：任务书提到 `xunit 2.9.x`。核对本地缓存后确认 **`Avalonia.Headless.XUnit 12.0.4` 依赖 `xunit.v3.extensibility.core 3.2.2`**（见 `~/.nuget/packages/avalonia.headless.xunit/12.0.4/*.nuspec`），与 xunit v2 不兼容。故测试栈采用 **xunit.v3 3.2.2**（缓存齐备）。详见 §6 与 §8 R8。

---

## 0. 阅读指南与硬约束

| 你是谁 | 先读 | 再读 |
|--------|------|------|
| 工程师 | §1.2 关键决策表 | §2 文件清单（逐文件照做）→ §3 契约 → §5 任务（T01→T05）→ §7 约定 |
| QA | §3.2 接口语义 · §3.4 VM 命令 | §5 各任务验收点 → §7 自检命令 → PRD §6 |
| 评审 | §1.2 · §8 | — |

**硬约束**
1. **无裸色值**：`src/HmiBuilder` 除 `Styles/Tokens.axaml`（唯一颜色定义处）与 `Styles/Metrics.axaml`（阴影字符串）外，任何 `.axaml`/`.cs` 不得出现 `#RRGGBB` / `rgb()` / `new SolidColorBrush(...)`；一律 `{DynamicResource dsw-…}`。自检命令见 §7.8。
2. **UI 只依赖 `HmiBuilder.Core` 的 `IHarnessBackend` + DTO + 事件 record**；`ScriptedHarnessBackend` 只在 `Bootstrapper.cs` 出现一次（组合根）。View/VM 里出现具体实现类型即违规。
3. `HmiBuilder.Core` **零 UI 依赖**（不引用 Avalonia、不引用 App 工程）。
4. 未在 `Directory.Packages.props` 声明的包不得使用；`PackageReference` 不写 `Version`（CPM）。
5. 契约以 PRD §5.1–5.3 为真源；本文档 §3 是其"落地副本 + 补充语义"，**如有冲突以 PRD 为准**并回报主理人。

---

## 1. 实现方案与框架选型（Part A-1）

### 1.1 总体架构（单进程）

```
┌──────────────────────────── 进程 HmiBuilder (Avalonia 12) ─────────────────────────────┐
│ Program.cs → AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont()…            │
│      │                                                                                  │
│ App.axaml  (RequestedThemeVariant + Resources: Tokens / Metrics / Icons / DataTemplates) │
│ App.axaml.cs = 组合根：Bootstrapper.Build() → 读 settings.json → ThemeService.Apply()      │
│                → MainWindow(DataContext=ShellViewModel).Show() → shell.InitializeAsync()  │
│                                                                                         │
│ Views (axaml, 零业务分支, code-behind 仅滚动/尺寸/焦点/掩码点击)                            │
│      │ {CompiledBinding} 双向/单向                                                       │
│ ViewModels (CommunityToolkit.Mvvm：ObservableObject + [ObservableProperty] + [RelayCommand])│
│      │ 事件泵：await foreach (var e in backend.SubscribeEventsAsync(...)) → switch 分发    │
│ Services (ThemeService / SettingsCoordinator / JsonSettingsStore / ClipboardService / Copy)│
└──────────────────────────────┬──────────────────────────────────────────────────────────┘
                               │ IHarnessBackend（进程内调用，无序列化、无端口）
┌──────────────────────────────▼──────────────────────────────────────────────────────────┐
│ HmiBuilder.Core（net10.0 类库，零 UI 依赖）                                                │
│  Abstractions/IHarnessBackend · Models(DTO+枚举) · Events(11 record) · Errors(HarnessException)│
│  Mock/ScriptedHarnessBackend（内存字典 + Channel<BackendEvent> + 4 脚本 + TimeProvider）      │
└─────────────────────────────────────────────────────────────────────────────────────────┘
```

### 1.2 关键决策表（必读）

| # | 决策 | 内容 | 理由 |
|---|------|------|------|
| D1 | 解决方案 | `HmiBuilder.sln`（经典 sln，PRD §5.0/§6 命名）；工程三分区 `src/` `tests/` `docs/`；根级共享文件 `Directory.Build.props` + `Directory.Packages.props` + `nuget.config` + `.editorconfig` + `.gitignore` | 对齐参考规范（`docs/参考规范-ddd-wpf-hmi.md` D1–D4、P1–P5）；CPM 集中版本 |
| D2 | 目标框架 | 全部 `net10.0`（App 用 `<OutputType>WinExe</OutputType>`，跨平台仍可 `dotnet run`） | 单一 TFM；WinExe 在 Windows 下不弹控制台 |
| D3 | 包版本 | **Avalonia 全家桶锁 12.0.4**（缓存里 `Avalonia.Themes.Fluent`/`Avalonia.Fonts.Inter` 只有 12.0.4，混用 12.1.1 会缺包） | 离线还原零风险（§6 逐包核对过缓存） |
| D4 | 测试栈 | **xunit.v3 3.2.2** + `Avalonia.Headless.XUnit 12.0.4` + `Microsoft.NET.Test.Sdk 17.14.1` + `xunit.runner.visualstudio 3.1.5`（测试工程 `<OutputType>Exe</OutputType>`） | Headless.XUnit 12.0.4 硬依赖 xunit.v3（§0 说明）；回退：`dotnet run --project tests/HmiBuilder.Tests` |
| D5 | DI | `Microsoft.Extensions.DependencyInjection 10.0.0`，组合根 `Bootstrapper.Build(...)`（可注入 `TimeProvider`/`ISettingsStore`/`IClipboardService` 供测试） | 组合根单点、测试可替换；PRD §5.6 认可 |
| D6 | 主题机制 | `ResourceDictionary.ThemeDictionaries`（`Light`/`Dark`）+ `DynamicResource` + `Application.Current.RequestedThemeVariant`；**资源键 = 源 token 名去掉 `--`**（`dsw-alias-label-primary`） | 与源 token 同名，可逐项比对；换肤零控件改动（P1-1） |
| D7 | 字体度量 | 字号走 5 个运行时资源（`dsh-content-font-size` / `dsh-body-line-height` / `dsh-secondary-font-size` / `dsh-secondary-line-height` / `dsh-code-font-size`），由 `ThemeService` 用 C# 算术写入（替代 CSS `calc()`） | Avalonia 无 `calc`；10–22 联动规则在 C# 一处实现（P1-2） |
| D8 | 字体族 | `.WithInterFont()` + `FontManagerOptions{ DefaultFamilyName="fonts:Inter#Inter", FontFallbacks=[PingFang SC, Microsoft YaHei, Noto Sans CJK SC] }` | 拉丁走 Inter（近似 SF）、CJK 走系统族；不引入 webfont 文件 |
| D9 | 布局 | `ShellView` 用 `Panel` 分层 + `Grid ColumnDefinitions="Auto,*"`；侧栏宽由 VM `SidebarWidth`(280/56/0) 绑定到容器 `Width`；**不绑 `ColumnDefinition.Width`**（非可视树，DataContext 不继承） | 规避 Avalonia 常见绑定坑 |
| D10 | 响应式三档 | `ShellViewModel.LayoutTier{ Wide(≥1024), Rail(<1024), Mobile(<768) }`，由 `MainWindow.SizeChanged` 调 `ShellViewModel.OnWindowWidthChanged(w)` 计算 | 与 PRD §4.1/§6 一致；纯 VM 可测 |
| D11 | 聊天列宽 | `ChatView.SizeChanged` → `ChatViewModel.SetColumnWidth(w)`：`ContentWidth = Min(Clamp(w*0.64, 680, 880), w-64)`，`ComposerWidth = Min(ContentWidth+32, w-32)`；节点 VM 同步 `ContainerWidth` | Avalonia 无 container query；用尺寸测量落在 code-behind（PRD §5.6 允许） |
| D12 | 消息流 | `ItemsControl`（`StackPanel` 面板，**不虚拟化**）+ 每个节点 VM 一个 `DataTemplate`；`ChatViewModel.Nodes` 有序；`turn.start` 的助手节点作为**锚点**，`reasoning/tool/approval` 节点插入锚点之前 | 与源站块顺序一致；规则确定可测 |
| D13 | 事件泵 | `ChatViewModel` 在 **UI 线程**启动 `await foreach (SubscribeEventsAsync(...))`，每条事件 `Dispatcher.UIThread.Post(() => ApplyEvent(ev))`（FIFO 保序） | 线程安全且顺序稳定；避免续体落到线程池后跨线程写集合 |
| D14 | Markdown | 自实现 `MarkdownParser`（纯函数，可测）→ `MarkdownBlock` 记录 → `Controls/MarkdownPresenter` 重建子控件（50ms 合并重建） | PRD §5.7 要求轻量自实现；不引第三方 markdown 包 |
| D15 | 图标 | `Styles/Icons.axaml` 里的 `StreamGeometry` 资源（内联 SVG path 数据），`Path` 使用；**零图片资源文件** | 几何与线宽可控、无需 Assets |
| D16 | 品牌字标 | `Controls/BrandWordmark.cs` / `FishLogo.cs`：`Control` + `Render(DrawingContext)`，path 数据从 `/tmp/_dsh_src/packages/client/ui-primitives/src/client/{BrandWordmark,FishLogo}.tsx` 复制（MIT，保留署名注释） | 避免 16KB SVG 变 XAML；可精确控制 `currentColor`→`Foreground` |
| D17 | 路由/视图切换 | 无导航框架：`ShellViewModel.CurrentView: object?`（`ChatViewModel` 或 `SettingsViewModel`）→ `ContentControl` + DataTemplate | 只有 2 个主视图；避免额外依赖 |
| D18 | 滚动条皮肤（P1-8） | `Styles/ScrollBarTheme.axaml`：自定义 `ControlTheme`（`x:Key="{x:Type ScrollBar}"`）放进 `App.Resources` 覆盖 Fluent 隐式主题；`Width=5`、thumb 圆角 2.5、`ScrollViewer.AllowAutoHide=False` | 模板优先级高于 Style，必须换 ControlTheme（§8 R1） |
| D19 | 输入框（P0-5） | `ComposerView` 用自定义 `ControlTheme` 的 `TextBox`（模板仅 `TextPresenter#PART_TextPresenter` + 水印 `TextBlock`），`AcceptsReturn=True`、`TextWrapping=Wrap`、`MaxHeight=336`、自增高 | Fluent TextBox 自带边框/下划线，样式覆盖不稳；换模板最确定（回退见 §8 R2） |
| D20 | 菜单/浮层（P0-11） | `Popup`（`IsLightDismissEnabled=True`、`Placement=BottomEdgeAlignedRight`）+ `Border Classes="menu-surface"`：**半透明底 `#B3FCFDFE`（深色 `#B32C2C2E`）+ `dsw-elevation-prominent` 阴影 + 圆角 16** 为主方案；模糊列为**可选增强** | Avalonia 无 `backdrop-filter`；**Avalonia 12 已无 `BlurEffect` 类**（11.x API；12 的 `Visual.Effect` 取 `IEffect`，具体类型为 `Avalonia.Media.Immutable.ImmutableBlurEffect`，XAML 可用性需实现时确认 10 分钟）。不可用则不模糊并登记差异（PRD §4.4 允许近似）；**不采用** `WindowTransparencyLevel.AcrylicBlur`（PRD §7 假设 1：不复刻原生毛玻璃） |
| D21 | 设置持久化 | `JsonSettingsStore`：macOS `~/Library/Application Support/HmiBuilder/settings.json`、Windows `%APPDATA%\HmiBuilder\`、Linux `~/.config/HmiBuilder/`；启动先读本地 → `ThemeService.Apply` → 再拉 `GetBootstrapAsync` → 本地值回灌后端 | 重启恢复外观（PRD §6 主题持久化）；写盘失败只记 Trace，不阻塞 |
| D22 | 快捷键 | `MainWindow.KeyBindings` 同时注册 `Ctrl+N` / `Meta+N`（新建会话）、`Ctrl+,` / `Meta+,`（设置） | Avalonia 不做 ⌘↔Ctrl 映射；双注册跨平台一致 |
| D23 | Core 可测性补充 | `ScriptedBackendOptions(ChunkDelayMs=35, ChunkSizeMin=2, ChunkSizeMax=6, ApprovalTimeout=120s)` 可注入；测试传 `ChunkDelayMs=1` + `FakeTimeProvider` | 单测秒级跑完（否则 4 剧本 × 1.5–4s）；属**增量**，不改 PRD 方法签名 |

### 1.3 解决方案与工程结构

```
avalonia-industry-harness/
├─ HmiBuilder.sln
├─ Directory.Build.props          # TFM/Nullable/ImplicitUsings/LangVersion=latest/Version=0.1.0/作者/许可证
├─ Directory.Packages.props       # CPM：全部 PackageVersion（唯一版本单点）
├─ nuget.config                   # 仅 nuget.org（离线还原走全局缓存）
├─ .editorconfig                  # 4 空格、文件作用域命名空间、Allman 大括号、一律大括号
├─ .gitignore                     # bin/ obj/ .vs/ .idea/ *.user logs/
├─ README.md
├─ docs/  PRD.md · ARCHITECTURE.md · class-diagram.mermaid · sequence-diagram.mermaid · 参考规范-ddd-wpf-hmi.md
├─ src/
│  ├─ HmiBuilder.Core/            # 契约层（§2.2）
│  └─ HmiBuilder/                 # Avalonia 应用（§2.3–§2.8）
└─ tests/
   └─ HmiBuilder.Tests/           # xunit.v3（§2.9）
```

**依赖方向（禁止反向）**：`HmiBuilder → HmiBuilder.Core`；`HmiBuilder.Tests → 两者`；`HmiBuilder.Core → 无（仅 BCL）`。

**csproj 要点**
- `Directory.Build.props`：`<TargetFramework>net10.0</TargetFramework>`、`Nullable=enable`、`ImplicitUsings=enable`、`LangVersion=latest`、`Version=0.1.0`、`Authors=jackhuclan`、`PackageLicenseExpression=MIT`、`Deterministic=true`。
- App csproj：`OutputType=WinExe`、`AvaloniaUseCompiledBindingsByDefault=true`（Avalonia 12 默认已是 true，显式写出）；`.axaml` 由 Avalonia 12 自动 glob 为 `AvaloniaXaml`（见包内 `AvaloniaBuildTasks.props`），不需手写 `AvaloniaResource`。
- **编译绑定默认开启** → 每个 `.axaml` 必须声明 `x:DataType`（或 `x:CompileBindings="False"`），`DataTemplate` 亦然。

### 1.4 组合根与启动顺序

`App.OnFrameworkInitializationCompleted`（仅当 `ApplicationLifetime is IClassicDesktopStyleApplicationLifetime`，headless 测试下为 `null`，因此不会自动建窗）：

1. `ServiceProvider provider = Bootstrapper.Build();`（注册表见 §1.5）
2. `local = provider.GetRequiredService<ISettingsStore>().Load();`
3. `provider.GetRequiredService<IThemeService>().Apply(local ?? SettingsCoordinator.DefaultSettings);` ← **先定主题再建窗**，等价源站"内联脚本防闪白"
4. `var shell = provider.GetRequiredService<ShellViewModel>();`
5. `var window = new MainWindow { DataContext = shell }; desktop.MainWindow = window; window.Show();`
6. `_ = shell.InitializeAsync();`（fire-and-forget，内部 try/catch → `ShellViewModel.ErrorMessage`）

### 1.5 DI 注册表（`Bootstrapper.Build`，全部 Singleton）

| 服务 | 实现 | 说明 |
|------|------|------|
| `TimeProvider` | `TimeProvider.System` | 测试注入 `FakeTimeProvider` |
| `ScriptedBackendOptions` | `new()`（ChunkDelayMs=35） | 测试注入 `ChunkDelayMs=1` |
| `IHarnessBackend` | `ScriptedHarnessBackend(time, options)` | **唯一**出现具体实现的注册行 |
| `ISettingsStore` | `JsonSettingsStore()` | 测试注入内存实现 |
| `IThemeService` | `ThemeService()` | 依赖 `Application.Current` |
| `IClipboardService` | `ClipboardService(() => (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow)` | 复制按钮 |
| `SettingsCoordinator` | `SettingsCoordinator(backend, theme, store)` | 设置读写 + 应用 + 落盘 |
| `SidebarViewModel` | 依赖 `IHarnessBackend` | 会话列表 |
| `ComposerViewModel` | 依赖 `SettingsCoordinator` | 输入卡 |
| `ChatViewModel` | 依赖 `IHarnessBackend`、`SettingsCoordinator`、`IClipboardService`、`ComposerViewModel` | 聊天主逻辑 |
| `SettingsViewModel` | 依赖 `SettingsCoordinator`、`IHarnessBackend` | 设置页 |
| `ShellViewModel` | 依赖 `IHarnessBackend`、`SettingsCoordinator`、`SidebarViewModel`、`ChatViewModel`、`SettingsViewModel` | 壳 + 视图切换 + 标题 |

`Bootstrapper.Build(TimeProvider? time = null, ScriptedBackendOptions? options = null, ISettingsStore? store = null, IClipboardService? clipboard = null)` —— 4 个可选参数供测试。

### 1.6 样式与主题组织

`App.axaml`：

```xml
<Application xmlns="https://github.com/avaloniaui"
             x:Class="HmiBuilder.App"
             RequestedThemeVariant="Default">
  <Application.Resources>
    <ResourceDictionary>
      <ResourceDictionary.MergedDictionaries>
        <ResourceInclude Source="/Styles/Tokens.axaml"/>          <!-- ThemeDictionaries: Light/Dark 颜色 -->
        <ResourceInclude Source="/Styles/Metrics.axaml"/>         <!-- 圆角/阴影/字号默认值（非主题相关） -->
        <ResourceInclude Source="/Styles/Icons.axaml"/>           <!-- StreamGeometry 图标 -->
        <ResourceInclude Source="/Styles/ScrollBarTheme.axaml"/>   <!-- ScrollBar ControlTheme（覆盖 P1-8） -->
        <ResourceInclude Source="/Styles/ControlThemes.axaml"/>    <!-- 按钮/输入框/chip/菜单 ControlTheme -->
      </ResourceDictionary.MergedDictionaries>
    </ResourceDictionary>
  </Application.Resources>
  <Application.DataTemplates>
    <DataTemplate DataType="vm:ShellViewModel"><v:ShellView/></DataTemplate>
    <!-- 其余见 §3.5 表 -->
  </Application.DataTemplates>
  <Application.Styles>
    <FluentTheme/>
    <StyleInclude Source="/Styles/Base.axaml"/>
    <StyleInclude Source="/Styles/Buttons.axaml"/>
    <StyleInclude Source="/Styles/Controls.axaml"/>
  </Application.Styles>
</Application>
```

- **只有 `Tokens.axaml` 定义颜色**：`<SolidColorBrush x:Key="dsw-alias-bg-base" Color="#FFFFFF"/>`（浅）/深色对应键值；`ThemeDictionaries` 的 `x:Key` 用 `Light`、`Dark`。
- `Metrics.axaml`：`CornerRadius`（`dsw-radius-xs…panel`）、`BoxShadows`（`dsw-shadow-lv1/2/3`）、`x:Double` 字号 5 项（默认 14/24/13/18/11）。
- 控件模板/样式：不写颜色字面量，全部 `{DynamicResource …}`。
- 主题切换：`Application.Current.RequestedThemeVariant = ThemeVariant.Dark|Light|Default`（`System`→`Default`）。

### 1.7 控件选型与自定义控件

| 需求 | 选型 | 说明 |
|------|------|------|
| 三栏骨架/抽屉 | `Panel` + `Grid` + `ContentControl` | `ShellView`；抽屉层 `IsVisible="{Binding IsDrawerOpen}"`，遮罩 `Border`（`dsw-alias-bg-mask-1`）`PointerPressed` 关抽屉 |
| 会话/节点列表 | `ItemsControl`（`StackPanel` 面板） | 不虚拟化（PRD 假设 6） |
| 滚动 | `ScrollViewer`（`Name=StreamScroll`）显式包住 `ItemsControl` + 自定义 `ScrollBar` 主题 | 跟随尾部逻辑在 `ChatView.axaml.cs` |
| 输入 | `TextBox`（自定义 ControlTheme） | `AcceptsReturn`、`TextWrapping=Wrap`、`MaxHeight=336`、自增高 |
| 折叠行（思考/工具） | `Button Classes="proc-row"`（`Command=ToggleCommand`）+ 展开区 `IsVisible="{Binding IsExpanded}"` | 行高 24、hover 变 secondary |
| 菜单（模型选择） | `Popup` + `Border Classes="menu-surface"` | `IsLightDismissEnabled` |
| 审批卡 | `Border Classes="approval-card"` + `Button Classes="outline"` / `"primary"` | 倒计时在 VM |
| 图标 | `Styles/Icons.axaml` 的 `StreamGeometry` + `Path` | 统一 16/14/12 尺寸 |
| 旋转图标 | `Controls/SpinIcon`（`Data` + `IsSpinning`，`DispatcherTimer` 40ms 驱动 `RotateTransform.Angle`） | 规避 `Style.Animations` 指 transform 的语法不确定性 |
| shimmer | `TextBlock Classes="shimmer"` + `Style.Animations`（`Opacity` 1→0.45 Alternate 0.9s，Foreground = 渐变画刷资源） | 只动画 `Opacity`（稳） |
| 品牌字标 | `Controls/BrandWordmark`、`Controls/FishLogo` | `Render()` + `StreamGeometry.Parse` |
| Markdown | `MarkdownParser`（纯）+ `Controls/MarkdownPresenter`（`StackPanel` 派生，`Text` 变化 → 50ms 合并重建） | 标题/段落/列表/粗斜/行内码/代码块/引用/分隔线 |
| 消息气泡 | `Border Classes="bubble"` + `SelectableTextBlock` | 圆角 20、`MaxWidth=BubbleMaxWidth` |
| 分割线（0.5px） | `Border Height="0.5"` 或 `BorderThickness="0,0,0,0.5"` | 颜色 `dsw-alias-border-l3` / `-l2` |

### 1.8 MVVM 分工

| 层 | 成员 | 禁止 |
|----|------|------|
| View（`Views/*.axaml`） | 布局、样式类、绑定、`DataTemplate`；code-behind 仅：滚动跟随、尺寸测量（`SizeChanged`）、掩码点击、焦点 | 业务分支、直接调 backend、出现 `ScriptedHarnessBackend` |
| ViewModel（`ViewModels/*`） | `ObservableObject` + `[ObservableProperty]` + `[RelayCommand]`；事件泵；节点增删改；命令可用性 | 直接 new 具体 backend、写文件、弹窗 |
| Service（`Services/*`） | 主题应用、设置协调与落盘、剪贴板、文案常量 | 触碰具体 View |
| Core（`HmiBuilder.Core`） | 契约/DTO/事件/错误 + mock 实现 | 引用 Avalonia |

### 1.9 构建、运行、发布

```bash
dotnet restore HmiBuilder.sln
dotnet build HmiBuilder.sln -c Release
dotnet run --project src/HmiBuilder          # 出原生窗口（1440×900，最小 960×640）
dotnet test HmiBuilder.sln                   # 失败时回退：dotnet run --project tests/HmiBuilder.Tests
# 发布（本机）：
dotnet publish src/HmiBuilder -c Release -r osx-arm64 --self-contained false
dotnet publish src/HmiBuilder -c Release -r win-x64     --self-contained false
```
- 无端口、无网络调用；会话数据仅内存（进程退出清空），仅外观设置落 `settings.json`。
- 平台注意：macOS 走 `Avalonia.Native`，Linux 需系统有 CJK 字体（`Noto Sans CJK`），Windows 走 `Avalonia.Win32`；三者随 `Avalonia.Desktop 12.0.4` 自动引入（缓存齐备）。

---

## 2. 完整文件清单（91 个文件，F01–F91）

> 列 `任务` 表示首个创建它的任务；"改"表示该任务修改已有文件。

### 2.1 根级与文档（10）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F01 | `HmiBuilder.sln` | 解决方案（`/src/`、`/tests/` 分组，3 个工程） | T01 |
| F02 | `Directory.Build.props` | 共享元数据：TFM/Nullable/ImplicitUsings/LangVersion/Version=0.1.0/Authors/MIT/Deterministic | T01 |
| F03 | `Directory.Packages.props` | CPM：全部 `PackageVersion`（§6 表逐条照抄） | T01 |
| F04 | `nuget.config` | `<clear/>` + 仅 `nuget.org` | T01 |
| F05 | `.editorconfig` | 4 空格、`charset=utf-8`、文件作用域命名空间、Allman、`csharp_prefer_braces=true` | T01 |
| F06 | `.gitignore` | `bin/ obj/ .vs/ .idea/ *.user logs/` | T01 |
| F07 | `README.md` | 启动/构建/测试/发布命令 + 10 步手动验收清单 + "数据仅内存"说明 | T05 |
| F08 | `docs/ARCHITECTURE.md` | 本文件（已产出） | 已产出 |
| F09 | `docs/class-diagram.mermaid` | 类图（Core 契约/实现 + App VM/服务，已产出） | 已产出 |
| F10 | `docs/sequence-diagram.mermaid` | 时序图 C1–C6（已产出） | 已产出 |

### 2.2 Core 契约工程（12）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F11 | `src/HmiBuilder.Core/HmiBuilder.Core.csproj` | 类库（net10.0，无包引用） | T01 |
| F12 | `src/HmiBuilder.Core/Models/HarnessEnums.cs` | 8 个枚举：`SessionStatus`、`NodeRole`、`NodeKind`、`NodeStatus`、`ApprovalRisk`、`ApprovalDecision`、`TurnEndStatus`、`ThemeMode`（PRD §5.1） | T02 |
| F13 | `src/HmiBuilder.Core/Models/Dtos.cs` | 全部 DTO record：`WorkspaceDto`、`SessionDto`、`ModelDto`、`SettingsDto`、`SettingsPatch`、`ToolInfoDto`、`ApprovalDto`、`ErrorInfoDto`、`ChatNodeDto`、`BootstrapDto`、`SessionDetailDto`、`TurnHandleDto` | T02 |
| F14 | `src/HmiBuilder.Core/Events/BackendEvent.cs` | `abstract record BackendEvent(string Type)` + 11 个事件 record（PRD §5.3 逐字） | T02 |
| F15 | `src/HmiBuilder.Core/Errors/HarnessException.cs` | `HarnessErrorCode` 枚举（5 值）+ `HarnessException(code,message,inner)` | T02 |
| F16 | `src/HmiBuilder.Core/Abstractions/IHarnessBackend.cs` | 12 个方法（PRD §5.2 逐字）+ 中文 `///` 文档（含"ct 必须被尊重""同一会话只保留一个订阅"） | T02 |
| F17 | `src/HmiBuilder.Core/Mock/ScriptedBackendOptions.cs` | 可调参数：`ChunkDelayMs=35`、`ChunkSizeMin=2`、`ChunkSizeMax=6`、`ApprovalTimeout=120s` | T02 |
| F18 | `src/HmiBuilder.Core/Mock/MockSeed.cs` | 种子与常量：1 工作区(`ws_default`/`工作区`)、2 模型(`deepseek-v3`、`deepseek-r1`)、默认 `SettingsDto(Light,14,"deepseek-v3")`、4 剧本 Markdown 文本、审批 `headline/description/command/risk`、错误文案、标题常量（`新会话`/`未命名`） | T02 |
| F19 | `src/HmiBuilder.Core/Mock/SessionState.cs` | 内部状态：`SessionState`（Id/Title/WorkspaceId/Status/UpdatedAt/Nodes/TurnIndex/CurrentTurn）、`TurnState`（TurnId/AssistantNodeId/Cts/Channel/ApprovalTcs/PendingApproval） | T02 |
| F20 | `src/HmiBuilder.Core/Mock/TurnRunner.cs` | 单轮执行器：`RunAsync`（按剧本发事件 + 维护节点文本）、`RequestStop()`、`ResolveApproval(approvalId, decision)`（含 `ApprovalClosed`）、审批等待与超时（`TimeProvider`） | T02 |
| F21 | `src/HmiBuilder.Core/Mock/MockScripts.cs` | 4 个剧本（索引 `n % 4`）+ `StreamText` 分块器（2–6 字/块、`ChunkDelayMs`）+ 错误分支（`/error` 前缀 或 `modelId=="mock-error"`） | T02 |
| F22 | `src/HmiBuilder.Core/Mock/ScriptedHarnessBackend.cs` | `IHarnessBackend` 唯一实现：内存字典 + 校验/错误码 + `Channel<BackendEvent>` 管理 + 订阅单例语义 + 调用 `TurnRunner` | T02 |

### 2.3 App 入口与装配（7）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F23 | `src/HmiBuilder/HmiBuilder.csproj` | WinExe；引用 Avalonia / Avalonia.Desktop / Avalonia.Themes.Fluent / Avalonia.Fonts.Inter / CommunityToolkit.Mvvm / Microsoft.Extensions.DependencyInjection + Core | T01 |
| F24 | `src/HmiBuilder/Program.cs` | `Main`（`StartWithClassicDesktopLifetime`）+ `public static AppBuilder BuildAvaloniaApp()`（`UsePlatformDetect().WithInterFont()` + `FontManagerOptions`） | T01 |
| F25 | `src/HmiBuilder/App.axaml` | Resources（Tokens/Metrics/Icons/ScrollBarTheme/ControlThemes）+ DataTemplates + Styles（Fluent + Base/Buttons/Controls） | T01 |
| F26 | `src/HmiBuilder/App.axaml.cs` | 组合根：`Bootstrapper.Build()` → 读本地设置 → `IThemeService.Apply` → `MainWindow{DataContext=ShellViewModel}` → `Show()` → `shell.InitializeAsync()`；`ApplicationLifetime` 守卫 | T01 骨架 → T03 定稿 |
| F27 | `src/HmiBuilder/Bootstrapper.cs` | `public static ServiceProvider Build(TimeProvider?, ScriptedBackendOptions?, ISettingsStore?, IClipboardService?)`，按 §1.5 注册 | T03 |
| F28 | `src/HmiBuilder/MainWindow.axaml` | 窗口 1440×900 / 最小 960×640、`Background=dsw-alias-bg-base`、`Title`、`KeyBindings`（Ctrl/Meta+N、Ctrl/Meta+,）、内容 `ShellView` | T01 骨架 → T03 |
| F29 | `src/HmiBuilder/MainWindow.axaml.cs` | `InitializeComponent` + `SizeChanged` → `ShellViewModel.OnWindowWidthChanged(Bounds.Width)` | T01 骨架 → T03 |

### 2.4 Services（8）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F30 | `src/HmiBuilder/Services/Copy.cs` | 全部中文文案常量（PRD §4.6）+ 补充键（`⌘N`、`已中断`、`处理中`、设置页行标题、窗口标题后缀）；`static class Copy` | T03 |
| F31 | `src/HmiBuilder/Services/IThemeService.cs` | `void Apply(SettingsDto settings)` + `ThemeVariant Resolve(ThemeMode)` | T03 |
| F32 | `src/HmiBuilder/Services/ThemeService.cs` | `RequestedThemeVariant` 设置 + 5 个字号资源写入（§3.6 公式）+ `Dispatcher.CheckAccess` 守卫 | T03 |
| F33 | `src/HmiBuilder/Services/ISettingsStore.cs` | `SettingsDto? Load()` / `void Save(SettingsDto)` | T03 |
| F34 | `src/HmiBuilder/Services/JsonSettingsStore.cs` | 路径解析（macOS `~/Library/Application Support/HmiBuilder`）+ `System.Text.Json` 读写；异常吞掉（`Trace.WriteLine`） | T03 |
| F35 | `src/HmiBuilder/Services/IClipboardService.cs` | `Task SetTextAsync(string text)` | T03 |
| F36 | `src/HmiBuilder/Services/ClipboardService.cs` | 通过 `Func<TopLevel?>` 取 `TopLevel.Clipboard`，调 `ClipboardExtensions.SetTextAsync`（Avalonia 12 里 `SetTextAsync` 是 `Avalonia.Input.Platform` 的扩展方法，需 `using Avalonia.Input.Platform;`）；失败静默 | T03 |
| F37 | `src/HmiBuilder/Services/SettingsCoordinator.cs` | `Current`（`SettingsDto`）、`DefaultSettings`、`event EventHandler? Changed`、`InitializeAsync(SettingsDto? local)`、`UpdateAsync(SettingsPatch)`（校验→后端→Theme→Save→事件） | T03 |

### 2.5 ViewModels（15）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F38 | `src/HmiBuilder/ViewModels/ViewModelBase.cs` | `abstract class ViewModelBase : ObservableObject` + `UiThread` 助手（`Post`/`InvokeAsync`） | T03 |
| F39 | `src/HmiBuilder/ViewModels/ShellViewModel.cs` | 壳：`IsReady/ErrorMessage`、`Tier/IsRail/IsMobile/IsSidebarInFlow/SidebarWidth/IsDrawerOpen`、`CurrentView`、`WindowTitle`、`Sidebar/Chat/Settings`、`ShowChatCommand/ShowSettingsCommand/ToggleSidebarCommand/NewSessionCommand/ToggleDrawerCommand`、`InitializeAsync()`、`OnWindowWidthChanged(double)` | T03（可选构造参数）→ T04/T05 仅装配 |
| F40 | `src/HmiBuilder/ViewModels/SidebarViewModel.cs` | `Sessions`、`IsEmpty`、`IsRail`、`RefreshAsync()`、`CreateSessionAsync()`、`SelectSessionAsync(SessionRowViewModel)`、`DeleteSessionAsync(SessionRowViewModel)`；事件 `SessionSelected`、`SessionDeleted`、`SettingsRequested`、`SessionsMutated` | T03 |
| F41 | `src/HmiBuilder/ViewModels/SessionRowViewModel.cs` | 行：`Id`、`Title`、`TimeText`、`IsSelected`、`SelectCommand`、`DeleteCommand`（构造注入回调） | T03 |
| F42 | `src/HmiBuilder/ViewModels/ChatViewModel.cs` | 聊天主逻辑：`Nodes`、`ActiveSessionId`、`ActiveSessionTitle`、`IsEmpty`、`IsRunning`、`IsSending`、`ContentWidth/ComposerWidth`、`Running`、`Composer`、`SelectSessionAsync`、`SendAsync`、`StopAsync`、`RetryAsync(nodeId)`、`StartEventPump`、`ApplyEvent(BackendEvent)`、`SetColumnWidth(double)`、事件 `SessionsChanged` | T04 |
| F43 | `src/HmiBuilder/ViewModels/ChatNodeViewModel.cs` | 抽象基类：`Id`、`Kind`、`Margin`、`ContainerWidth`、`CreatedAt` | T04 |
| F44 | `src/HmiBuilder/ViewModels/UserMessageViewModel.cs` | `Text`、`BubbleMaxWidth` | T04 |
| F45 | `src/HmiBuilder/ViewModels/AssistantMessageViewModel.cs` | `Text`（流式）、`IsStreaming`、`IsLatest`、`IsInterrupted`、`CopyCommand`、`RetryCommand` | T04 |
| F46 | `src/HmiBuilder/ViewModels/ReasoningViewModel.cs` | `Text`、`IsExpanded`、`IsRunning`、`ToggleCommand`、`Header`（`思考`） | T04 |
| F47 | `src/HmiBuilder/ViewModels/ToolCallViewModel.cs` | `ToolName/Title/ArgsPreview/Output`、`Status`、`IsExpanded`、`IsRunning`、`IsDone`、`IsError`、`ToggleCommand` | T04 |
| F48 | `src/HmiBuilder/ViewModels/ApprovalCardViewModel.cs` | `Headline/Description/Command/Risk`、`Decision`、`IsPending`、`IsResolved`、`AllowCommand/DenyCommand`、`DenyLabel`（倒计时）、`BannerText`、`StatusNote` | T04 |
| F49 | `src/HmiBuilder/ViewModels/ErrorRowViewModel.cs` | `Title`、`Message`、`Code` | T04 |
| F50 | `src/HmiBuilder/ViewModels/RunningStatusViewModel.cs` | `IsActive`、`Text`、`StartedAt`、`Start()/Stop()`、`DispatcherTimer` 250ms tick、`m:ss` 格式化 | T04 |
| F51 | `src/HmiBuilder/ViewModels/ComposerViewModel.cs` | `Text`、`Models`、`SelectedModelId`、`IsHero`、`IsRunning`、`IsSending`、`CanSend`、`PrimaryActionTip`、`Placeholder`、`SendCommand/StopCommand/PrimaryActionCommand`、`IsMenuOpen/ToggleMenuCommand`、`SelectModelCommand` | T04 |
| F52 | `src/HmiBuilder/ViewModels/SettingsViewModel.cs` | `Theme`（三选命令）、`FontSizeValue`（10–22）、`ModelId`、`ErrorMessage`、`PersistenceInfo`、`CloseRequested` 事件、`SetThemeCommand`、`SelectModelCommand` | T05 |

### 2.6 Views（14）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F53 | `src/HmiBuilder/Views/ShellView.axaml` | 根：主网格（侧栏 `Width=SidebarWidth` + `ContentControl Content=CurrentView`）+ 抽屉层（遮罩 + 侧栏 280）+ 加载/错误条 | T03 |
| F54 | `src/HmiBuilder/Views/ShellView.axaml.cs` | 仅掩码 `PointerPressed` → `CloseDrawer`；无业务 | T03 |
| F55 | `src/HmiBuilder/Views/SidebarView.axaml` | 侧栏：`IsRail=false` 分支（品牌行 60 + 新建会话 38 + `工作区` 分组 + 会话行列表 + `设置` 行 42）与 `IsRail=true` 分支（56 轨：logo + 新建 + 会话图标 + 设置） | T03 |
| F56 | `src/HmiBuilder/Views/SidebarView.axaml.cs` | 仅 `InitializeComponent` | T03 |
| F57 | `src/HmiBuilder/Views/ChatView.axaml` | 主区：标题栏 40 + 滚动流（`ScrollViewer Name=StreamScroll`）内 `ItemsControl`（5 个内联 `DataTemplate`）+ 运行态 + `ComposerView`；空态切 `HeroView` | T04 |
| F58 | `src/HmiBuilder/Views/ChatView.axaml.cs` | `SizeChanged` → `SetColumnWidth`；`ScrollChanged` 跟随尾部（阈值 48px，`ScrollToEnd` 走 `DispatcherPriority.Background`） | T04 |
| F59 | `src/HmiBuilder/Views/HeroView.axaml` | 空态栈（gap 12）：标题行（`FishLogo` 24 + `探索未至之境` 26/32 wt500 + `预览版` 徽标）→ 工作区行 28 → `ComposerView`（`IsHero=true`） | T04 |
| F60 | `src/HmiBuilder/Views/HeroView.axaml.cs` | 仅 `InitializeComponent` | T04 |
| F61 | `src/HmiBuilder/Views/ComposerView.axaml` | 输入卡（圆角 28 + `dsw-elevation-soft` + `Padding=8,0,0,4`）：`TextBox`（自定义 ControlTheme）+ 工具行（`+` / 模式 chip / 模型 chip + 发送按钮）+ 模型 `Popup` 菜单 | T04 |
| F62 | `src/HmiBuilder/Views/ComposerView.axaml.cs` | 仅 `InitializeComponent`（Enter 发送走 `KeyBindings`，见 §7.4） | T04 |
| F63 | `src/HmiBuilder/Views/ApprovalCardView.axaml` | 审批卡：外 `Margin=8,32,12,32` + 卡 1px `dsw-alias-state-warn-secondary`、圆角 20、底 `dsw-specific-input-major`、`dsw-shadow-lv2`；提示条 + 正文 + 按钮组 | T04 |
| F64 | `src/HmiBuilder/Views/ApprovalCardView.axaml.cs` | 仅 `InitializeComponent` | T04 |
| F65 | `src/HmiBuilder/Views/SettingsView.axaml` | 设置页：40 头部（`← 返回`）+ `外观` 卡（主题三选/字号滑杆/模型单选）+ `通用` 卡（数据源、版本、设置文件路径） | T05 |
| F66 | `src/HmiBuilder/Views/SettingsView.axaml.cs` | 仅 `InitializeComponent` | T05 |

### 2.7 Controls / Markdown（6）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F67 | `src/HmiBuilder/Controls/FishLogo.cs` | `Control`；`Foreground`/`Size`；`Render` 画 `FISH_LOGO_PATH`（viewBox 23.16×17.04，等比）；MIT 署名注释 | T04 |
| F68 | `src/HmiBuilder/Controls/BrandWordmark.cs` | `Control`；viewBox 182×24（鲸鱼 + deepseek 字形 + HARNESS 徽标）；path 数组从源 `BrandWordmark.tsx` 复制 | T04 |
| F69 | `src/HmiBuilder/Controls/SpinIcon.cs` | `Control`；`Data`(Geometry)、`IsSpinning`；`DispatcherTimer` 40ms 步进 `RotateTransform.Angle` | T04 |
| F70 | `src/HmiBuilder/Controls/MarkdownPresenter.cs` | `StackPanel` 派生；`Text` 变更 → 50ms 合并重建子控件（标题/段落/列表/代码块/引用/分隔线 + 行内粗斜/行内码） | T04 |
| F71 | `src/HmiBuilder/Markdown/MarkdownBlock.cs` | 块记录：`HeadingBlock(Level,Text)`、`ParagraphBlock(Text)`、`ListBlock(Ordered,Items)`、`CodeBlock(Language,Code)`、`QuoteBlock(Text)`、`RuleBlock` | T04 |
| F72 | `src/HmiBuilder/Markdown/MarkdownParser.cs` | 纯函数 `Parse(string) → IReadOnlyList<MarkdownBlock>`（围栏代码块/标题/列表/引用/分隔线/段落） | T04 |

### 2.8 样式与资源（7）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F73 | `src/HmiBuilder/Styles/Tokens.axaml` | **唯一颜色定义处**：`ThemeDictionaries` Light/Dark 全部 `dsw-*` 画刷（§3.6 键表 + PRD §4.2 值） | T01 |
| F74 | `src/HmiBuilder/Styles/Metrics.axaml` | `CornerRadius`（`dsw-radius-*`）、`BoxShadows`（`dsw-shadow-lv1/2/3`）、字号 5 个 `x:Double` | T01 |
| F75 | `src/HmiBuilder/Styles/Icons.axaml` | `StreamGeometry` 图标：plus、folder、chat、settings、panel-left、chevron-down、send、stop、terminal、file、check、copy、retry、brain、alert、close、search、globe、eye、arrow-left | T01 |
| F76 | `src/HmiBuilder/Styles/Base.axaml` | 全局：`Window`/`UserControl` 默认字体与前景；`TextBlock` 默认 14/24；`:focus-visible` 2px 环（`dsw-alias-state-business-primary`）；`Classes="shimmer"` 动画；`Classes="tabular"` | T01 |
| F77 | `src/HmiBuilder/Styles/Buttons.axaml` | `Button.primary`（36/12/`0,14`）/`.outline`/`.ghost`/`.row`（会话行 32、设置行 42）/`.proc-row`（24）/`.round-icon`（32 正圆 `dsw-specific-selector`）/`.round-icon.sm`(28)/`.send`（`dsw-alias-button-info-fill`） | T01 |
| F78 | `src/HmiBuilder/Styles/Controls.axaml` | `Border.bubble`、`.input-card`、`.approval-card`、`.menu-surface`、`.chip`、`.badge-preview`、`.msg-actions`、`.sidebar-row`、`.workspace-row`、`.error-dot` + ControlThemes（输入框、chip、菜单项） | T01 |
| F79 | `src/HmiBuilder/Styles/ScrollBarTheme.axaml` | `ControlTheme x:Key="{x:Type ScrollBar}"`：`Width=5`、thumb 圆角 2.5、`dsw-alias-scrollbar-bg-l1`、`:pointerover` → `-hover-l1`（侧栏组用 l2） | T01 |

### 2.9 测试（10）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F80 | `tests/HmiBuilder.Tests/HmiBuilder.Tests.csproj` | xunit.v3 Exe 测试工程；引用 Core + App + Avalonia.Headless + Avalonia.Headless.XUnit + `Microsoft.Extensions.TimeProvider.Testing` | T02 |
| F81 | `tests/HmiBuilder.Tests/TestAppBuilder.cs` | `[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]` + `BuildAvaloniaApp()` = `AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions{ UseHeadlessDrawing = true })` | T02 |
| F82 | `tests/HmiBuilder.Tests/Support/EventCollector.cs` | `CollectAsync(IAsyncEnumerable<BackendEvent>, timeout)` → `List<BackendEvent>`；`WaitForAsync<TEvent>(predicate)` | T02 |
| F83 | `tests/HmiBuilder.Tests/Core/BackendContractTests.cs` | bootstrap 形状（1 工作区/2 模型/0 会话/默认设置）、会话 CRUD 与 `UpdatedAt` 倒序、`NotFound`/`BadRequest`、`TurnRunning`、标题默认值与 24 字截断 | T02 |
| F84 | `tests/HmiBuilder.Tests/Core/ScriptedTurnTests.cs` | 4 剧本事件序列断言（`turn.start`→…→`turn.end(Done)`）、节点 id 一致、文本累计等于剧本、`n%4` 轮转 | T02 |
| F85 | `tests/HmiBuilder.Tests/Core/ApprovalFlowTests.cs` | 第 4 剧本 `approval.request`；`Allow`/`AllowOnce`；`Deny`（`tool.end(Error)` + `已跳过该命令`）；重复提交 → `ApprovalClosed`；未知 approvalId → `NotFound` | T02 |
| F86 | `tests/HmiBuilder.Tests/Core/ApprovalTimeoutTests.cs` | `FakeTimeProvider` 推进 120s → 自动 deny 路径 | T02 |
| F87 | `tests/HmiBuilder.Tests/Core/StopAndErrorTests.cs` | `StopTurnAsync` 中途 → `turn.end(Stopped)` 且文本保留；`/error` 与 `mock-error` → `error` + `turn.end(Error)` | T02 |
| F88 | `tests/HmiBuilder.Tests/Core/SettingsCoordinatorTests.cs` | `UpdateSettingsAsync` 校验（fontSize 越界/未知 modelId/非法枚举 → `BadRequest`）、成功返回、`SettingsCoordinator` 落盘与 `Changed`、`JsonSettingsStore` 往返（临时目录） | T05 |
| F89 | `tests/HmiBuilder.Tests/Headless/ShellSmokeTests.cs` | `[AvaloniaFact]`：主窗口（`MainWindow` + `ShellViewModel`）可构建并 `Show()`；`WindowTitle`；主题切换后 `TryFindResource(key, ThemeVariant.Dark, out _)` 命中深色；`OnWindowWidthChanged` → Wide/Rail/Mobile 与 `SidebarWidth`（1440/1100/700） | T05 |
| F90 | `tests/HmiBuilder.Tests/Headless/ChatFlowSmokeTests.cs` | `[AvaloniaFact]`：新建会话 → 发送 → `Dispatcher.UIThread.RunJobs()` → `Nodes` 出现 user + assistant；`turn.end` 后 `IsRunning=false`；审批卡出现并可执行 `AllowCommand`（`ChunkDelayMs=1`） | T05 |
| F91 | `tests/HmiBuilder.Tests/Support/TestDoubles.cs` | `InMemorySettingsStore`、`NoopClipboardService`、`StubThemeService`（记录 Apply 调用） | T02 |

---

## 3. 数据结构与接口（Part A-3）

### 3.1 Core 契约（**与 PRD §5.1–5.4 逐条一致**，可直接照抄）

```csharp
namespace HmiBuilder.Core.Models;

public enum SessionStatus { Idle, Running }
public enum NodeRole { User, Assistant }
public enum NodeKind { Text, Reasoning, Tool, Approval, Error }
public enum NodeStatus { Running, Done, Error }
public enum ApprovalRisk { Normal, Warn }
public enum ApprovalDecision { Allow, AllowOnce, Deny }
public enum TurnEndStatus { Done, Stopped, Error }
public enum ThemeMode { Light, Dark, System }

public sealed record WorkspaceDto(string Id, string Name, string Path);
public sealed record SessionDto(string Id, string Title, string WorkspaceId, SessionStatus Status, DateTimeOffset UpdatedAt);
public sealed record ModelDto(string Id, string Label, string Provider, bool Reasoning);
public sealed record SettingsDto(ThemeMode Theme, int ContentFontSize, string ModelId);
public sealed record SettingsPatch(ThemeMode? Theme = null, int? ContentFontSize = null, string? ModelId = null);
public sealed record ToolInfoDto(string Name, string Title, string? ArgsPreview);
public sealed record ApprovalDto(string ApprovalId, string Headline, string? Description,
    string? Command, ApprovalRisk Risk, ApprovalDecision? Decision);
public sealed record ErrorInfoDto(string Title, string Message, string? Code);
public sealed record ChatNodeDto
{
    public required string Id { get; init; }
    public required NodeRole Role { get; init; }
    public required NodeKind Kind { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public string? Text { get; init; }
    public NodeStatus? Status { get; init; }
    public ToolInfoDto? Tool { get; init; }
    public ApprovalDto? Approval { get; init; }
    public ErrorInfoDto? Error { get; init; }
}
public sealed record BootstrapDto(string UserName, IReadOnlyList<WorkspaceDto> Workspaces,
    IReadOnlyList<ModelDto> Models, SettingsDto Settings, string ActiveWorkspaceId);
public sealed record SessionDetailDto(SessionDto Session, IReadOnlyList<ChatNodeDto> Nodes);
public sealed record TurnHandleDto(string TurnId, ChatNodeDto UserNode);
```

```csharp
namespace HmiBuilder.Core.Events;
public abstract record BackendEvent(string Type);
public sealed record TurnStartEvent(string TurnId, string AssistantNodeId)          : BackendEvent("turn.start");
public sealed record ReasoningStartEvent(string NodeId)                            : BackendEvent("reasoning.start");
public sealed record ReasoningDeltaEvent(string NodeId, string Text)               : BackendEvent("reasoning.delta");
public sealed record TextDeltaEvent(string NodeId, string Text)                    : BackendEvent("text.delta");
public sealed record ToolStartEvent(string NodeId, ToolInfoDto Tool)               : BackendEvent("tool.start");
public sealed record ToolDeltaEvent(string NodeId, string Text)                    : BackendEvent("tool.delta");
public sealed record ToolEndEvent(string NodeId, NodeStatus Status, string? Output): BackendEvent("tool.end");
public sealed record ApprovalRequestEvent(string NodeId, ApprovalDto Approval)     : BackendEvent("approval.request");
public sealed record ApprovalResolvedEvent(string NodeId, string ApprovalId, ApprovalDecision Decision)
                                                                                   : BackendEvent("approval.resolved");
public sealed record TurnEndEvent(string TurnId, TurnEndStatus Status, int DurationMs): BackendEvent("turn.end");
public sealed record ErrorEvent(string? NodeId, string Code, string Message)       : BackendEvent("error");
```

```csharp
namespace HmiBuilder.Core.Errors;
public enum HarnessErrorCode { BadRequest, NotFound, TurnRunning, ApprovalClosed, Internal }
public sealed class HarnessException : Exception
{
    public HarnessErrorCode Code { get; }
    public HarnessException(HarnessErrorCode code, string message, Exception? inner = null) : base(message, inner) => Code = code;
}
```

```csharp
namespace HmiBuilder.Core.Abstractions;
public interface IHarnessBackend
{
    Task<BootstrapDto> GetBootstrapAsync(CancellationToken ct = default);
    Task<IReadOnlyList<SessionDto>> ListSessionsAsync(string? workspaceId = null, CancellationToken ct = default);
    Task<SessionDto> CreateSessionAsync(string? workspaceId = null, string? title = null, CancellationToken ct = default);
    Task<SessionDetailDto> GetSessionAsync(string sessionId, CancellationToken ct = default);
    Task<SessionDto> RenameSessionAsync(string sessionId, string title, CancellationToken ct = default);
    Task DeleteSessionAsync(string sessionId, CancellationToken ct = default);
    Task<TurnHandleDto> SendMessageAsync(string sessionId, string text, string? modelId = null, CancellationToken ct = default);
    IAsyncEnumerable<BackendEvent> SubscribeEventsAsync(string sessionId, string? turnId = null, CancellationToken ct = default);
    Task StopTurnAsync(string turnId, CancellationToken ct = default);
    Task ResolveApprovalAsync(string turnId, string approvalId, ApprovalDecision decision, CancellationToken ct = default);
    Task<SettingsDto> GetSettingsAsync(CancellationToken ct = default);
    Task<SettingsDto> UpdateSettingsAsync(SettingsPatch patch, CancellationToken ct = default);
}
```

### 3.2 `ScriptedHarnessBackend` 语义（工程师按此实现）

| 成员 | 语义 / 校验顺序 |
|------|-----------------|
| 种子 | `BootstrapDto("本地用户", [ws_default「工作区」], [deepseek-v3/DeepSeek/false, deepseek-r1/DeepSeek/true], SettingsDto(Light,14,"deepseek-v3"), "ws_default")`；0 会话 |
| `GetBootstrapAsync` | 返回当前内存态（`Settings` 取最新） |
| `ListSessionsAsync(workspaceId?)` | `workspaceId` 为 null → 用 `ActiveWorkspaceId`；按 `UpdatedAt` 降序 |
| `CreateSessionAsync` | `workspaceId` 非法 → `BadRequest`；`title` 空/空白 → 用 `新会话`；`Status=Idle`、`UpdatedAt=now` |
| `GetSessionAsync` | 不存在 → `NotFound`；`Nodes` 为**当前累计快照**（流式中途也返回部分文本：节点列表与 `Text` 同源） |
| `RenameSessionAsync` | 不存在 → `NotFound`；`title` 空白或 >200 字 → `BadRequest` |
| `DeleteSessionAsync` | 不存在 → `NotFound`；若有运行中轮次 → 取消之（channel 完成） |
| `SendMessageAsync` | ① session 不存在 → `NotFound`；② `text` 空白 → `BadRequest`；③ `Status==Running` → `TurnRunning`；④ 写 user 节点；⑤ 建 `TurnState`（`turnId="t_{n}"`、`assistantNodeId="n_{k}"`、`Channel.CreateUnbounded`、`Cts`、`firstUserText`、`modelId`）；⑥ **先登记 channel 映射，再** `Task.Run(RunAsync)`；⑦ 返回 `TurnHandleDto` |
| `SubscribeEventsAsync(sessionId, turnId?, ct)` | ① session 不存在 → `NotFound`；② 解析 turn：`turnId` null → 该会话 `CurrentTurn`，无进行中轮次 → **返回空流并正常结束**（不抛）；`turnId` 指向不存在 → `NotFound`；③ **同会话只保留一个活动订阅**：内部每会话 `CancellationTokenSource`，新订阅先取消旧订阅；④ `await foreach (channel.Reader.ReadAllAsync(ct))`；⑤ channel 完成（`turn.end` 后 `Writer.TryComplete()`）→ 正常结束 |
| `StopTurnAsync(turnId)` | 未知 turnId → `NotFound`；已结束 → 静默成功（幂等）；运行中 → `runner.RequestStop()`（取消 Cts，runner 补发 `turn.end(Stopped)`） |
| `ResolveApprovalAsync(turnId, approvalId, decision)` | turn 不存在 → `NotFound`；approvalId 不存在 → `NotFound`；该 approval 已有决定/已超时 → `ApprovalClosed`；否则落决定并唤醒等待 |
| `UpdateSettingsAsync(patch)` | `ContentFontSize` 不在 10–22 → `BadRequest`；`ModelId` 不在模型表 → `BadRequest`；`Theme` 非枚举定义值 → `BadRequest`；成功返回最新 `SettingsDto` |
| 并发 | `ConcurrentDictionary<string, SessionState>`；单会话内脚本串行；多会话并行；节点增删改在 `lock(session)` 内 |

**剧本选择**：`index = session.TurnIndex++ % 4`（会话内第 1 轮 index=0）。错误分支判定：`firstUserText.TrimStart().StartsWith("/error")` 或 `modelId == "mock-error"`。

**剧本内容**（文本放 `MockSeed`，与 PRD §5.5 四条一致）。每块 `if (options.ChunkDelayMs > 0) await Task.Delay(options.ChunkDelayMs, timeProvider, ct); else await Task.Yield();`，块长 `ChunkSizeMin..ChunkSizeMax`（`Random(1234)` 固定种子保证可复现）。

**审批文案（`MockSeed`）**：`headline="需要执行命令"`、`description="该命令会删除 ./tmp/cache 下的文件"`、`command="rm -rf ./tmp/cache"`、`risk=Warn`、`approvalId="a_{n}"`。

### 3.3 类图

见 `docs/class-diagram.mermaid`（图 1：Core 契约与实现；图 2：App 的 Services/ViewModels/Views）。关系摘要：

```
IHarnessBackend <|.. ScriptedHarnessBackend ──► SessionState ──► ChatNodeDto
                                            └──► TurnRunner ──► MockScripts / Channel<BackendEvent>
ShellViewModel ──► SidebarViewModel ──► SessionRowViewModel
               ├──► ChatViewModel ──► ChatNodeViewModel(abstract) ──► 6 个具体节点 VM
               │                  ├──► ComposerViewModel
               │                  └──► RunningStatusViewModel
               └──► SettingsViewModel ──► SettingsCoordinator ──► IHarnessBackend / IThemeService / ISettingsStore
```

### 3.4 ViewModel 属性 / 命令表

**ShellViewModel**（`x:DataType="vm:ShellViewModel"`）

| 成员 | 类型 | 绑定去向 |
|------|------|----------|
| `IsReady` / `ErrorMessage` | bool / string? | ShellView 加载/错误条 |
| `Tier` | `LayoutTier`（`Wide`/`Rail`/`Mobile`） | 逻辑判定 |
| `IsRail` | bool | 同步给 `Sidebar.IsRail` |
| `IsMobile` / `IsSidebarInFlow` | bool | 主网格侧栏列可见性 |
| `SidebarWidth` | double（280/56/0） | 侧栏容器 `Width` |
| `IsDrawerOpen` | bool | 抽屉层 `IsVisible` |
| `CurrentView` | object?（`ChatViewModel`/`SettingsViewModel`） | `ContentControl.Content` |
| `WindowTitle` | string | `Window.Title` |
| `Sidebar` / `Chat` / `Settings` | VM | 子视图 |
| `ShowChatCommand` / `ShowSettingsCommand` | `IRelayCommand` | 返回 / 设置行 |
| `ToggleSidebarCommand` | `IRelayCommand` | 品牌行收起按钮 |
| `NewSessionCommand` | `IAsyncRelayCommand` | 新建会话 + ⌘N |
| `ToggleDrawerCommand` | `IRelayCommand` | 窄屏抽屉开关 |
| `InitializeAsync()` / `OnWindowWidthChanged(double)` | `Task` / void | App 与 `MainWindow.SizeChanged` 调用 |

**ChatViewModel**

| 成员 | 类型 | 说明 |
|------|------|------|
| `Nodes` | `ObservableCollection<ChatNodeViewModel>` | 有序渲染源 |
| `ActiveSessionId` / `ActiveSessionTitle` | string? | 标题栏、窗口标题 |
| `IsEmpty` | bool | `Nodes.Count==0` → Hero |
| `IsRunning` / `IsSending` | bool | 停止按钮 / 旋转弧 |
| `ContentWidth` / `ComposerWidth` | double | §1.2 D11 |
| `Running` | `RunningStatusViewModel` | 运行态 |
| `Composer` | `ComposerViewModel` | 输入卡 |
| `SelectSessionAsync(string?)` / `NewSessionAsync()` | `Task` | 切/建会话 |
| `SendAsync(string text)` | `Task` | 发送 + 起事件泵 |
| `StopAsync()` | `Task` | 停止 |
| `RetryAsync(string nodeId)` | `Task` | 用该节点之前最近的用户文本重发 |
| `SetColumnWidth(double w)` | void | 计算并下发 `ContainerWidth` |
| `ApplyEvent(BackendEvent evt)` | void | UI 线程调用，§3.5 规则 |
| `SessionsChanged` | `event EventHandler?` | turn.end 后通知 Shell 刷新侧栏/标题 |

**ChatNodeViewModel 子类**

| VM | 关键属性 | 命令 | Margin（流内） |
|----|----------|------|-----------------|
| `UserMessageViewModel` | `Text`、`BubbleMaxWidth = Min(0.702*ContainerWidth, 0.82*ContainerWidth)` | — | `0,12,0,0` |
| `AssistantMessageViewModel` | `Text`、`IsStreaming`、`IsLatest`、`IsInterrupted` | `CopyCommand`、`RetryCommand` | `0,12,0,12` |
| `ReasoningViewModel` | `Text`、`IsExpanded`、`IsRunning`、`Header="思考"` | `ToggleCommand` | `0,0,0,4` |
| `ToolCallViewModel` | `Title`、`ArgsPreview`、`Output`、`Status`、`IsRunning/IsDone/IsError`、`IsExpanded` | `ToggleCommand` | `0,0,0,4` |
| `ApprovalCardViewModel` | `Headline`、`Description`、`Command`、`Risk`、`Decision`、`IsPending`、`IsResolved`、`DenyLabel`、`BannerText`、`StatusNote` | `AllowCommand`、`DenyCommand` | `0,8,0,12`（视图内再加左右 32） |
| `ErrorRowViewModel` | `Title`、`Message`、`Code` | — | `0,12,0,12` |

**ComposerViewModel**：`Text`（TwoWay）、`Models`、`SelectedModelId`、`IsHero`、`IsRunning`、`IsSending`、`CanSend`、`Placeholder`、`PrimaryActionTip`、`PrimaryActionCommand`（运行中 → Stop，否则 → Send）、`IsMenuOpen`、`ToggleMenuCommand`、`SelectModelCommand(ModelDto)`。

**SettingsViewModel**：`Theme`、`FontSizeValue`（double，TwoWay 滑杆）、`ModelId`、`ErrorMessage`、`PersistenceInfo`、`SetThemeCommand(ThemeMode)`、`SelectModelCommand(ModelDto)`、`CloseRequested`。

### 3.5 AXAML 绑定契约（`DataTemplate` 表 + 事件→VM 规则）

`App.axaml` `<Application.DataTemplates>` 必须包含（跨视图复用）：

| `x:DataType` | 视图 |
|--------------|------|
| `vm:ShellViewModel` | `views:ShellView` |
| `vm:ChatViewModel` | `views:ChatView` |
| `vm:SettingsViewModel` | `views:SettingsView` |
| `vm:SidebarViewModel` | `views:SidebarView` |
| `vm:ApprovalCardViewModel` | `views:ApprovalCardView` |

`ChatView.axaml` 的 `ItemsControl` 内用内联 `<DataTemplates>` 提供：`UserMessageViewModel`、`AssistantMessageViewModel`、`ReasoningViewModel`、`ToolCallViewModel`、`ErrorRowViewModel`（`x:DataType` 必写）；`SidebarView.axaml` 内联 `SessionRowViewModel` 模板。

**事件 → VM 规则（`ChatViewModel.ApplyEvent`，UI 线程）**

| 事件 | 规则 |
|------|------|
| `turn.start` | 追加 `AssistantMessageViewModel(Id=AssistantNodeId, Text="")` 到 `Nodes` 尾；记 `_anchor = vm`；`IsRunning=true`；`Running.Start()` |
| `reasoning.start` | 建 `ReasoningViewModel(nodeId, IsRunning=true)`，`Nodes.Insert(indexOf(_anchor), vm)` |
| `reasoning.delta` | 找到该 node → `Text += delta` |
| `text.delta` | 目标为 `_anchor` → `Text += delta`（`IsStreaming=true`） |
| `tool.start` | 建 `ToolCallViewModel(nodeId, tool, Status=Running)`，插到锚点前 |
| `tool.delta` | `Output += delta` |
| `tool.end` | `Status = status`；`Output = output ?? Output` |
| `approval.request` | 建 `ApprovalCardViewModel` 插到锚点前；启动倒计时 |
| `approval.resolved` | `Decision = decision`；`IsPending=false`；停倒计时；`StatusNote` = `已允许`/`已拒绝`/`已超时` |
| `turn.end` | `IsRunning=false`；`Running.Stop()`；`IsStreaming=false`；`_anchor.IsLatest=true`（清上一条）；`Status==Stopped` → 末尾助手节点 `IsInterrupted=true`；`SessionsChanged?.Invoke` |
| `error` | 追加 `ErrorRowViewModel(请求出错, message, code)` 到 `Nodes` 尾（`NodeId` 有值时优先更新对应节点） |

### 3.6 资源键表（`Styles/Tokens.axaml` 必须定义的键，值取 PRD §4.2）

命名规则：**源 token 去掉 `--` 直接作为资源键**（`--dsw-alias-label-primary` → `dsw-alias-label-primary`）。
类型：颜色键 = `SolidColorBrush`；圆角键 = `CornerRadius`；阴影键 = `BoxShadows`；字号键 = `x:Double`。

**`ThemeDictionaries[Light]` / `[Dark]`（颜色）**

`dsw-alias-bg-base`、`dsw-alias-bg-layer-1/2/3`、`dsw-alias-bg-mask-1`、
`dsw-specific-sidebar-fill`、`dsw-specific-bubble`、`dsw-specific-input-major`、`dsw-specific-selector`、
`dsw-alias-markdown-code-block`、`dsw-alias-markdown-code-block-banner`、`dsw-alias-markdown-inline-code`、
`dsw-alias-label-primary`、`-secondary`、`-tertiary`、`-caption`、`-on-color`、`-primary-bluish`、
`dsw-alias-label-deep-diving`、`-deep-diving-shimmer`、`dsw-alias-link`、
`dsw-alias-border-l1/2/3/4`、
`dsw-alias-interactive-bg-hover`、`-active`、`-hover-solid`、
`dsw-alias-button-primary-fill`、`-primary-hover`、`-elevated-fill`、`-floating-hover`、`-info-fill`、`-info-hover`、
`dsw-alias-state-business-primary`、`-business-tertiary`、`-success-primary`、`-warn-primary`、`-warn-secondary`、`-warn-tertiary`、`-error-primary`、`-done-primary`、
`dsw-alias-scrollbar-bg-l1/l2`、`dsw-alias-scrollbar-hover-l1/l2`、`dsw-alias-toast-bg`、
`dsw-elevation-soft`、`dsw-elevation-prominent`（`BoxShadows`，因阴影内 0.5px 描边色随主题而放入 ThemeDictionaries）

**需预计算（Avalonia 无 `color-mix`）**

| 键 | Light | Dark |
|----|-------|------|
| `dsw-alias-label-deep-diving` | `#345EBA` | `#7D9ADE` |
| `dsw-alias-label-deep-diving-shimmer` | `#243D80` | `#8ABCFE` |
| `dsw-alias-label-primary-bluish` | `#0E3074` | `#F9FAFB` |

**非主题（`Metrics.axaml`）**

| 键 | 值 |
|----|----|
| `dsw-radius-xs/sm/md/lg/xl/panel` | `CornerRadius` 4 / 8 / 12 / 16 / 20 / 28 |
| `dsw-shadow-lv1` | `0 2 4 0 #0D000000` |
| `dsw-shadow-lv2` | `0 4 12 0 #05000000, 0 2 8 0 #0A000000` |
| `dsw-shadow-lv3` | `0 0 1 0 #33000000, 0 0 4 0 #05000000, 0 12 32 0 #14000000` |
| `dsh-content-font-size` | `14.0` |
| `dsh-body-line-height` | `24.0` |
| `dsh-secondary-font-size` | `13.0` |
| `dsh-secondary-line-height` | `18.0` |
| `dsh-code-font-size` | `11.0` |

**字号联动（`ThemeService.Apply` 内 C# 实现，PRD §4.3）**

```csharp
int s = Math.Clamp(settings.ContentFontSize, 10, 22);
double delta = s - 14;
app.Resources["dsh-content-font-size"]     = (double)s;
app.Resources["dsh-body-line-height"]      = 24 + delta;
app.Resources["dsh-secondary-font-size"]   = Math.Min(s - 1, Math.Max(13, s - 2));
app.Resources["dsh-secondary-line-height"] = 18 + delta;
app.Resources["dsh-code-font-size"]        = 11.0;
```

### 3.7 几何常量落点速查（PRD §4.4 的 Avalonia 取值）

| 项 | 值 | 落点 |
|----|----|------|
| 侧栏 / 轨 | 280 / 56 | `ShellViewModel.SidebarWidth` |
| 侧栏内距 | `6,8` | SidebarView 根 `Padding` |
| 品牌行 / 新建 / 分组头 / 会话行 / 设置行 | 60 / 38 / 36 / 32 / 42 | SidebarView 字面量 `Height` |
| 会话行内距 | `5,9`，圆角 12，gap 6 | `Button.row` |
| 标题栏 | 高 40，`Padding=20,10,28,0`，底 0.5px `border-l3` | ChatView |
| 滚动区 | `Padding=16,16,32,16` | `ScrollViewer` |
| 列宽 | §1.2 D11 | VM |
| 气泡 | 圆角 20、`Padding=10,16`、14/22、`MaxWidth=BubbleMaxWidth` | `Border.bubble` + UserMessage VM |
| 过程行 | 高 24、图标 16、gap 6、13/24，嵌套缩进 22/8 + 左 0.5px `border-l2` | `Button.proc-row` |
| 运行态行 | 高 28、`Margin=0,4,0,0`、12/22、上方 0.5px 线 | ChatView（绑定 `Running`） |
| 输入卡 | 圆角 28、`Padding=8,0,0,4`、gap 12、阴影 `dsw-elevation-soft`、侧余量 16 | `Border.input-card`；`ComposerWidth` |
| 输入区 | `Padding=4,8,0,14`、14/24、`MinHeight` 36（docked）/52（hero）、`MaxHeight` 336 | ComposerView `TextBox` |
| 工具行 | `Padding=4,8,8`、gap 12（<560 宽收 8） | ComposerView |
| 圆按钮 / chip | 32 正圆 / 28 高、圆角 8、`Padding=0,4,0,8`、max 360 | `Button.round-icon` / `Button.chip` |
| 审批卡 | 1px `warn-secondary`、圆角 20、`dsw-shadow-lv2`；提示条 `Padding=10,16` 13/18；正文 `Padding=12,16,0` gap 6；标题 15/24 wt500 | ApprovalCardView |
| 错误行 | 3 列（10/`*`/Auto）gap 8、点 8、标题 13/20 wt600 | ErrorRow 模板 |
| 菜单 | 圆角 16、`Padding=4`、行高 34、min 144 / max 360 | `Border.menu-surface` |
| 遮罩 | `dsw-alias-bg-mask-1` | ShellView |

---

## 4. 程序调用流程（Part A-4）

### 4.1 C1 启动 / DI / 主题初始化

```mermaid
sequenceDiagram
  autonumber
  participant P as Program
  participant A as App(组合根)
  participant B as Bootstrapper
  participant ST as ISettingsStore
  participant TS as IThemeService
  participant W as MainWindow
  participant SH as ShellViewModel
  participant API as IHarnessBackend

  P->>P: BuildAvaloniaApp().StartWithClassicDesktopLifetime(args)
  P->>A: OnFrameworkInitializationCompleted（ApplicationLifetime 为 ClassicDesktopStyleApplicationLifetime）
  A->>B: Build(TimeProvider.System, ScriptedBackendOptions, JsonSettingsStore, ClipboardService)
  B-->>A: ServiceProvider（全部 Singleton，见 §1.5）
  A->>ST: Load() → 本地 SettingsDto 或 null
  A->>TS: Apply(local ?? 默认) —— 建窗之前
  TS->>TS: RequestedThemeVariant = Light / Dark / Default
  TS->>TS: Resources["dsh-*"] = 14 / 24 / 13 / 18 / 11 派生值
  A->>W: new MainWindow { DataContext = shell }
  A->>W: Show()（1440×900，最小 960×640）
  W->>SH: SizeChanged → OnWindowWidthChanged(1440) → Tier=Wide, SidebarWidth=280
  A->>SH: InitializeAsync()（fire-and-forget，异常写 ErrorMessage）
  SH->>API: GetBootstrapAsync()
  API-->>SH: BootstrapDto（1 工作区 / 2 模型 / 默认设置 / 0 会话）
  SH->>SH: 本地设置存在且与后端不同 → SettingsCoordinator.InitializeAsync(local)
  SH->>SH: Sidebar.RefreshAsync() → ListSessionsAsync() → 0 行 → IsEmpty=true
  SH->>SH: IsReady=true, WindowTitle="DeepSeek Harness"
```

### 4.2 C2 首屏 bootstrap（Hero）与新建 / 切换会话

```mermaid
sequenceDiagram
  autonumber
  participant U as 用户
  participant SH as ShellViewModel
  participant SB as SidebarViewModel
  participant CH as ChatViewModel
  participant API as IHarnessBackend
  participant W as MainWindow

  SH->>CH: ActiveSessionId = null → IsEmpty=true
  SH->>SH: CurrentView = Chat → ChatView 显示 Hero（边距 24，栈 gap 12）
  Note over CH: HeroView：FishLogo 24 + 「探索未至之境」26/32 + 「预览版」徽标 + 工作区行 28 + 输入卡（Hero，MinHeight 52）

  U->>SB: 点击「新建会话」（或 Ctrl / Meta + N）
  SB->>API: CreateSessionAsync(activeWorkspaceId, null)
  API-->>SB: SessionDto（Title="新会话", Status=Idle）
  SB->>SB: Sessions.Insert(0, 行 VM)，IsSelected=true
  SB-->>SH: 事件 SessionSelected(session)
  SH->>CH: SelectSessionAsync(id)
  CH->>API: GetSessionAsync(id)
  API-->>CH: SessionDetailDto(session, Nodes=[])
  CH->>CH: Nodes.Clear(), IsEmpty=true（仍 Hero）
  CH->>CH: ActiveSessionId=id, ActiveSessionTitle="新会话"
  SH->>W: WindowTitle = "新会话 — DeepSeek Harness"
  Note over U,W: 切换其它会话（点击行）同路径。若 Session.Status==Running → 额外 StartEventPump(turnId=null) 接管当前轮次
```

### 4.3 C3 发送消息 → 事件流 → 流式渲染

```mermaid
sequenceDiagram
  autonumber
  participant U as 用户
  participant CP as ComposerViewModel
  participant CH as ChatViewModel
  participant API as IHarnessBackend
  participant TR as TurnRunner
  participant CHN as Channel-事件
  participant D as Dispatcher(UI 线程)

  U->>CP: 输入文本 + Enter（KeyBinding → PrimaryActionCommand）
  CP->>CH: SendAsync(text)
  CH->>CH: IsSending=true（按钮旋转弧）
  CH->>API: SendMessageAsync(sessionId ?? 先 CreateSessionAsync, text, settings.ModelId)
  API->>API: 校验（空白→BadRequest，Running→TurnRunning），写 user 节点，建 TurnState + Channel
  API->>TR: Task.Run(RunAsync)（先登记 channel，故不丢 turn.start）
  API-->>CH: TurnHandleDto(turnId, UserNode)
  CH->>CH: Nodes.Add(UserMessageViewModel)，IsSending=false，IsRunning=true
  CH->>CH: StartEventPump()（UI 线程启动）
  CH->>API: await foreach SubscribeEventsAsync(sessionId, turnId, pumpCt)
  TR->>TR: 播剧本（index%4），每块 await Task.Delay(ChunkDelayMs, TimeProvider, stopCt)
  loop 每个事件（约 30–50ms 一块）
    TR->>CHN: Emit(TextDeltaEvent / ReasoningDeltaEvent / ToolDeltaEvent …)
    CHN-->>CH: MoveNext 返回 BackendEvent（在 UI SynchronizationContext 上恢复）
    CH->>D: Post(() => ApplyEvent(evt))
    D->>CH: ApplyEvent → 更新 Text / 插入节点 / 启动计时
    CH->>CH: 属性通知 → 绑定刷新（正文逐字追加）
    CH->>CH: 跟随尾部：Extent-Offset-Viewport ≤ 48px → ScrollToEnd
  end
  TR->>CHN: Emit(TurnEndEvent(turnId, Done, durationMs))，Writer.TryComplete()
  CHN-->>CH: TurnEnd → 枚举结束
  CH->>CH: IsRunning=false，Running.Stop()，IsStreaming=false，IsLatest / IsInterrupted 收尾
  CH-->>SH: SessionsChanged → 刷新侧栏（UpdatedAt / 标题）+ 窗口标题
  CH->>API: pumpCt.Cancel（释放订阅）
```

### 4.4 C4 审批两分支（allow / deny + 超时）

```mermaid
sequenceDiagram
  autonumber
  participant U as 用户
  participant AV as ApprovalCardViewModel
  participant CH as ChatViewModel
  participant API as IHarnessBackend
  participant TR as TurnRunner
  participant CHN as Channel-事件

  TR->>CHN: Emit(ToolStartEvent(run_command)) → Emit(ApprovalRequestEvent)
  CHN-->>CH: 两事件 → 插工具行（running）+ 审批卡（IsPending=true，倒计时 120s）
  TR->>TR: await approvalTcs.Task.WaitAsync(ApprovalTimeout, timeProvider, stopCt)

  alt 允许
    U->>AV: 点击「允许」（拒绝按钮仍显示 拒绝 (Ns) 倒计时）
    AV->>CH: ResolveApprovalAsync(turnId, approvalId, Allow)
    CH->>API: ResolveApprovalAsync → TR.ResolveApproval 唤醒 → 返回
    TR->>CHN: Emit(ToolEndEvent(Done, output)) → Emit(ApprovalResolvedEvent(Allow))
    TR->>CHN: Emit(TextDeltaEvent …) → Emit(TurnEndEvent(Done))
  else 拒绝
    U->>AV: 点击「拒绝 (Ns)」
    AV->>CH: ResolveApprovalAsync(turnId, approvalId, Deny)
    TR->>CHN: Emit(ToolEndEvent(Error)) → Emit(ApprovalResolvedEvent(Deny))
    TR->>CHN: Emit(TextDeltaEvent("已跳过该命令")) → Emit(TurnEndEvent(Done))
  else 120s 超时
    TR->>TR: 超时视为 Deny（同 Deny 分支）
    Note over TR: 之后对该 approval 的任何提交 → HarnessException(ApprovalClosed)，UI 静默忽略
  end
  CHN-->>CH: ApprovalResolved → 卡片按钮禁用、提示条中性化、StatusNote = 已允许 / 已拒绝 / 已超时
```

### 4.5 C5 停止生成

```mermaid
sequenceDiagram
  autonumber
  participant U as 用户
  participant CP as ComposerViewModel
  participant CH as ChatViewModel
  participant API as IHarnessBackend
  participant TR as TurnRunner
  participant CHN as Channel-事件

  U->>CP: 点击「停止生成」（IsRunning=true → PrimaryAction 为 Stop）
  CP->>CH: StopAsync()
  CH->>API: StopTurnAsync(turnId)
  API->>TR: RequestStop() → Cts.Cancel()
  TR->>TR: Task.Delay 抛 OperationCanceledException（或审批等待被拒绝）
  TR->>CHN: Emit(TurnEndEvent(turnId, Stopped, durationMs))，TryComplete
  CHN-->>CH: TurnEnd(Stopped) → IsRunning=false，末尾助手节点 IsInterrupted=true（「已中断」标记）
  CH->>CH: 已生成文本保留（节点不删除）
  CH-->>U: 发送键回到「发送」，操作行出现
```

### 4.6 C6 主题 / 字号 / 模型切换与持久化

```mermaid
sequenceDiagram
  autonumber
  participant U as 用户
  participant SV as SettingsViewModel
  participant CO as SettingsCoordinator
  participant API as IHarnessBackend
  participant TS as IThemeService
  participant FS as ISettingsStore
  participant APP as Application

  U->>SV: 选择「深色」/ 拖动字号滑杆（10–22）/ 选择模型
  SV->>CO: UpdateAsync(SettingsPatch(Theme=Dark)) 等
  CO->>API: UpdateSettingsAsync(patch)（校验失败 → HarnessException(BadRequest)）
  API-->>CO: 最新 SettingsDto
  CO->>TS: Apply(settings)
  TS->>APP: RequestedThemeVariant = ThemeVariant.Dark
  TS->>APP: Resources["dsh-content-font-size" …] = 派生值
  CO->>FS: Save(settings) → settings.json（失败仅记 Trace）
  CO-->>SV: Changed 事件 → Current 更新（滑杆 / 单选回显）
  APP-->>U: 所有 DynamicResource 立即换肤（零控件改动）
  Note over CO,FS: 下次启动：JsonSettingsStore.Load() → ThemeService.Apply → InitializeAsync 回灌后端
```

---

## 5. 任务列表（Part B，5 个任务 T01–T05）

### T01 · 解决方案、工程脚手架与主题底座（P0）

| 项 | 内容 |
|----|------|
| 依赖 | 无 |
| 文件 | F01–F07（根配置）· F11（Core csproj，空类库）· F23、F25、F26 骨架、F28 骨架、F29 骨架 · F73–F79（7 个样式/资源文件） |
| 实现要点 | ① 按 §6 逐条写 `Directory.Packages.props`；② `Tokens.axaml` 按 §3.6 键表 + PRD §4.2 值填两个 `ThemeDictionaries`（含 3 个预计算色、scrollbar、`dsw-elevation-*`）；③ `Metrics.axaml` 圆角/阴影/字号默认值；④ `Icons.axaml` 20 个 `StreamGeometry`（16×16 viewBox 自绘线性图标，线宽 1.5）；⑤ `Base.axaml`/`Buttons.axaml`/`Controls.axaml`/`ScrollBarTheme.axaml` 只引用 `{DynamicResource}`；⑥ `Program.BuildAvaloniaApp()` 设 `FontManagerOptions`（D8）；⑦ `MainWindow.axaml` 临时内容：居中 `TextBlock`（`DeepSeek Harness · UI clone`）+ 一个临时 `ScrollViewer`（便于看滚动条皮肤）；⑧ `App.axaml.cs` 暂 `new MainWindow().Show()`（T03 换组合根） |
| 验收点 | `dotnet restore` 离线成功（全部命中缓存）→ `dotnet build -c Release` 0 警告 0 错误；`dotnet run --project src/HmiBuilder` 出 1440×900 窗口、背景 = `dsw-alias-bg-base`；临时把 `RequestedThemeVariant` 改 `Dark` 后整窗变色且滚动条 5px 换色；§7.8 自检 1/4 条通过 |

### T02 · Core 契约与 `ScriptedHarnessBackend` + Core 单测（P0）

| 项 | 内容 |
|----|------|
| 依赖 | T01 |
| 文件 | F12–F22（Core 11 个文件）· F80、F81、F82、F83–F87、F91（测试工程 + Core 测试 + 测试替身） |
| 实现要点 | ① DTO/事件/错误/接口 **逐字**按 §3.1；② `ScriptedHarnessBackend` 按 §3.2 语义表（校验顺序、channel 先登记、订阅单例、幂等 stop、`ApprovalClosed`）；③ `TurnRunner` 每 delta 同步更新 `SessionState.Nodes`（快照与事件同源）；④ 4 剧本与分块器（`Random(1234)`）；⑤ 错误分支与停止分支；⑥ 审批等待 `approvalTcs.Task.WaitAsync(options.ApprovalTimeout, timeProvider, stopCt)`（语义见 §7.5）；⑦ 文案与 PRD §5.5 一致；⑧ Core 测试全部 `ChunkDelayMs=1`，超时用 `FakeTimeProvider` |
| 验收点 | `dotnet test` 中 Core 用例全绿（bootstrap 形状、CRUD 与排序、4 剧本事件序列、allow/allowOnce/deny、`ApprovalClosed`、`NotFound`、`TurnRunning`、`BadRequest`、120s 超时、stop→Stopped、`/error`→Error）；`HmiBuilder.Core.csproj` 无任何 `PackageReference`；App 可引用 Core 且编译通过 |

### T03 · 服务层 + 壳层（Shell / Sidebar）+ 组合根装配（P0/P1）

| 项 | 内容 |
|----|------|
| 依赖 | T01、T02 |
| 文件 | F30–F37（Services 8）· F38–F41（VM 4）· F53–F56（ShellView / SidebarView 各 2）· F27（Bootstrapper）· 改 F26 / F28 / F29 |
| 实现要点 | ① `ThemeService` 按 §3.6 公式；② `JsonSettingsStore` 路径（macOS 分支）+ 容错；③ `SettingsCoordinator`（`DefaultSettings = SettingsDto(Light,14,"deepseek-v3")`）；④ `ShellViewModel` 构造为 `(IHarnessBackend, SettingsCoordinator, SidebarViewModel, ChatViewModel? = null, SettingsViewModel? = null)` —— **可选参数**，T04/T05 只需在 `Bootstrapper` 注册并传入；参数为 null 时 `CurrentView` 保持 null（视图空白不报错）；⑤ 三档 `LayoutTier` 与 `SidebarWidth`（D10）、`WindowTitle`；⑥ `SidebarView` 双分支（展开/56 轨）+ 会话行单选高亮 + `暂无会话` + `设置` 行；⑦ `ShellView` 主网格 + 抽屉层；⑧ `Bootstrapper` 注册表按 §1.5 |
| 验收点 | 启动后侧栏 280；窗口 <1024 收 56 轨、<768 主列被遮罩拦截且抽屉可开/关；「新建会话」→ `Sessions` 多一行 `新会话`；点行 → 选中态切换（hover 与 selected 同底）；`设置` 行可见（点击暂无效，T05 接上）；改 `settings.json` 后重启外观恢复；`WindowTitle` 随选中会话变化 |

### T04 · 聊天域：Hero / 流 / 运行态 / 折叠行 / 审批卡 / 输入卡（P0/P1）

| 项 | 内容 |
|----|------|
| 依赖 | T03 |
| 文件 | F42–F51（10 个 VM）· F57–F64（ChatView、HeroView、ComposerView、ApprovalCardView 各 2）· F67–F72（Controls 4 + Markdown 2）· 改（`Bootstrapper` 注册 `ChatViewModel`/`ComposerViewModel` 并传入 Shell） |
| 实现要点 | ① 事件泵与 `ApplyEvent` 按 §3.5（锚点插入、`IsLatest`、`IsInterrupted`）；② `SetColumnWidth`（D11）并下发 `ContainerWidth`；③ 运行态 250ms tick + `深度求索中[，用时 m:ss ···]`；④ 折叠行展开/收起 + `SpinIcon`（运行旋转 → 完成转 `dsw-alias-state-success-primary`）；⑤ 审批卡倒计时（1s `DispatcherTimer`，`DenyLabel`）与三种 resolve 文案；⑥ 输入卡：圆角 28、自增高 `TextBox`（`MaxHeight=336`）、四态发送键、模型 `Popup` 菜单（右对齐）；⑦ `MarkdownPresenter` 50ms 合并重建 + 代码块（`dsw-alias-markdown-code-block` + banner + 等宽 11）；⑧ 滚动跟随（阈值 48px）与 `HeroView` 空态 |
| 验收点 | Hero 同 PRD §4.5（鲸鱼 24 / 26-32 wt500 标题 / 预览版徽标 / 工作区行 28 / 输入卡 min 52）；发送后气泡右对齐且 `MaxWidth=0.702×列宽`；正文逐字流出、尾部运行态计时（12/22 `dsw-alias-label-deep-diving` + shimmer + 上方 0.5px 线）；4 剧本分别触发文本/思考/工具/审批/错误；审批 allow / deny / 超时三态与按钮禁用；停止后「已中断」标记；模型菜单半透明浮层；1440×900 下 `ContentWidth≈742`、`ComposerWidth≈774` |

### T05 · 设置页 + 字号/主题联动 + Headless 冒烟测试 + README（P1/交付）

| 项 | 内容 |
|----|------|
| 依赖 | T03、T04 |
| 文件 | F52（SettingsViewModel）· F65、F66（SettingsView）· F88、F89、F90（测试）· F07（README）· 改（`Bootstrapper` 注册 `SettingsViewModel` 并传入 Shell；`Sidebar.SettingsRequested` → `ShowSettingsCommand`；`Settings.CloseRequested` → `ShowChat`） |
| 实现要点 | ① 设置页头部 40（`← 返回`）+ `外观`（主题三选、字号滑杆 10–22 + 数值、模型单选）+ `通用`（数据源=`进程内内存`、版本=`0.1.0`、设置文件路径）；行高 42、卡圆角 12；② `FontSizeValue` 变化 → 120ms 防抖后 `UpdateAsync`；③ Headless 测试按 §3.4 / §3.5 断言；④ README 含 10 步手动验收清单 |
| 验收点 | 改主题/字号/模型即时生效并写 `settings.json`，重启恢复；`dotnet test` 全绿（Core + Headless）；`dotnet build -c Release` 0 警告；Headless 用例在无显示器环境可跑；§7.8 自检通过；README 清单可照做 |

### 任务依赖图

```mermaid
graph LR
  T01["T01 脚手架与主题底座"] --> T02["T02 Core 契约与 Mock"]
  T01 --> T03["T03 服务层+壳层+装配"]
  T02 --> T03
  T03 --> T04["T04 聊天域"]
  T03 --> T05["T05 设置页+Headless 测试+README"]
  T04 --> T05
```

---

## 6. 依赖包清单（精确版本，逐包核对过本地缓存）

`Directory.Packages.props`（CPM，唯一版本单点）：

| 分组 | 包 | 版本 | 缓存证据 | 使用工程 |
|------|----|------|----------|----------|
| UI | `Avalonia` | `12.0.4` | ✓（另有 12.1.1，但 Themes/Fonts 只有 12.0.4，**统一 12.0.4**） | App（Tests 传递） |
| UI | `Avalonia.Desktop` | `12.0.4` | ✓（Native/X11/HarfBuzz/Skia/Win32/FreeDesktop 均 12.0.4 ✓） | App |
| UI | `Avalonia.Themes.Fluent` | `12.0.4` | ✓ | App |
| UI | `Avalonia.Fonts.Inter` | `12.0.4` | ✓ | App |
| UI | `Avalonia.Headless` | `12.0.4` | ✓ | Tests |
| UI | `Avalonia.Headless.XUnit` | `12.0.4` | ✓（依赖 `xunit.v3.extensibility.core 3.2.2`） | Tests |
| MVVM/DI | `CommunityToolkit.Mvvm` | `8.4.2` | ✓ | App |
| MVVM/DI | `Microsoft.Extensions.DependencyInjection` | `10.0.0` | ✓ | App |
| 测试 | `xunit.v3` | `3.2.2` | ✓（`xunit.v3.mtp-v1 3.2.2` → `xunit.v3.core.mtp-v1 3.2.2` → `Microsoft.Testing.Platform 1.9.1` 全在缓存） | Tests |
| 测试 | `xunit.runner.visualstudio` | `3.1.5` | ✓ | Tests |
| 测试 | `Microsoft.NET.Test.Sdk` | `17.14.1` | ✓（`Microsoft.TestPlatform.ObjectModel 17.13.0/17.14.1` ✓） | Tests |
| 测试 | `Microsoft.Extensions.TimeProvider.Testing` | `10.4.0` | ✓（含 net10.0 资产、无额外依赖、含 `FakeTimeProvider`） | Tests |

**不引入**：`Avalonia.ReactiveUI`、`Avalonia.Diagnostics`（缓存仅 11.x）、`Avalonia.Controls.DataGrid`、`Serilog`、`MediatR`、第三方 Markdown 库、`Microsoft.Extensions.Configuration.*`（settings.json 用 `System.Text.Json`）、`FluentAssertions`、`Moq`。

**csproj 引用清单**（不写 `Version`）

- `HmiBuilder.Core`：无 `PackageReference`。
- `HmiBuilder`：`Avalonia`、`Avalonia.Desktop`、`Avalonia.Themes.Fluent`、`Avalonia.Fonts.Inter`、`CommunityToolkit.Mvvm`、`Microsoft.Extensions.DependencyInjection`；`ProjectReference` → Core。
- `HmiBuilder.Tests`：`xunit.v3`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk`、`Avalonia.Headless`、`Avalonia.Headless.XUnit`、`Microsoft.Extensions.TimeProvider.Testing`；`ProjectReference` → Core、App；`<OutputType>Exe</OutputType>`（xunit v3 必需）。

---

## 7. 共享知识 / 跨文件约定（Part B-8）

### 7.1 命名与代码风格

| 项 | 约定 |
|----|------|
| 命名空间 | 与目录一致；文件作用域（`namespace HmiBuilder.ViewModels;`）；Core 为 `HmiBuilder.Core.*` |
| 文件/类型 | 一文件一主类型；文件名 = 类型名 |
| 字段 | 私有字段 `_camelCase`；常量 PascalCase；静态只读 PascalCase |
| 大括号 | Allman；`if/foreach/for` **一律**带大括号 |
| `var` | 仅类型明显处（`new Foo()`）；其余显式类型 |
| 文档注释 | 公开类型/成员中文 `/// <summary>`，说明"为什么" |
| 可观察对象 | `public partial class XxxViewModel : ObservableObject` + `[ObservableProperty] private string _text = "";` + `[RelayCommand] private async Task SendAsync()` |
| 命令命名 | 方法 `FooAsync` → 生成 `FooCommand` |
| View 命名 | `Views/XxxView.axaml`（`x:Class="HmiBuilder.Views.XxxView"`）；内联 `DataTemplate` 必写 `x:DataType` |
| 测试命名 | `Subject_condition_expectation`（如 `SendMessage_whitespace_throws_BadRequest`） |
| 提交信息 | 中文 Conventional Commits + 版本尾注，如 `feat(chat): 消息流与运行态 (0.1.0)`；版本只改 `Directory.Build.props` |

### 7.2 资源键与样式 Class 约定

- 颜色/圆角/阴影/字号：**只用 `{DynamicResource …}`**（禁止 `{StaticResource}`，会失去换肤）。
- 几何尺寸：字面量（`Height="38"`）；跨文件复用或运行时要变的才进资源/VM（侧栏宽、列宽、字号）。
- 样式 Class 白名单（`Styles/*.axaml` 定义的，视图只准用这些）：`primary`、`outline`、`ghost`、`row`、`proc-row`、`round-icon`、`sm`、`send`、`chip`、`bubble`、`input-card`、`approval-card`、`menu-surface`、`badge-preview`、`msg-actions`、`latest`、`shimmer`、`tabular`、`sidebar-row`、`workspace-row`、`error-dot`。
- 新增 Class 必须同时在 `Styles` 定义，否则视为死类名（评审会查）。
- 图标：`<Path Data="{StaticResource icon-send}"/>`（纯几何可用 StaticResource）。

### 7.3 绑定约定（编译绑定默认开启）

- 每个 `.axaml` 根元素写 `x:DataType`；`DataTemplate` 写 `x:DataType`。
- 视图内一律 `{Binding ...}`（已编译）；`ControlTheme` 模板内只用 `{TemplateBinding ...}` 或同模板内 `$parent[Type]`。
- **禁止 `$parent[ItemsControl]` / `$parent[UserControl]` 反向取 VM 上下文**：需要上下文（列宽、父命令）时由 VM 下发属性（`ContainerWidth`、行 VM 自带回调命令）。
- 双向绑定只用于 `TextBox.Text`、`Slider.Value`；其余只读。
- `ObservableCollection<T>` 只在 UI 线程增删改。

### 7.4 线程 / Dispatcher / 输入约定

1. **所有 VM 突变都在 UI 线程**：`ChatViewModel.ApplyEvent` 只经 `Dispatcher.UIThread.Post(() => ApplyEvent(evt))` 调用；`ApplyEvent` 内不 `await`。
2. `ApplyEvent` 入口断言 `Dispatcher.UIThread.CheckAccess()`（否则再 Post 一次）。
3. 事件泵在 UI 线程启动（由 UI 线程的命令调用），`await foreach` 续体回 UI 线程；后端的 `TurnRunner` 在后台线程只写 `Channel`（线程安全）。
4. 禁止在 VM 里 `Task.Run` 做 UI 工作。
5. `ThemeService.Apply` 若不在 UI 线程 → `Dispatcher.UIThread.Post`。
6. 滚动跟随 `ScrollToEnd` 用 `Dispatcher.UIThread.Post(..., DispatcherPriority.Background)`，避免测量期抖动。
7. 输入：`TextBox` 绑 `Text`（TwoWay，即时更新）；Enter 发送用 `KeyBindings`（`KeyBinding Gesture="Enter" Command="{Binding PrimaryActionCommand}"`）；Shift+Enter 由 `AcceptsReturn` 处理。若 Enter 手势与换行冲突，改为 `ComposerView.axaml.cs` 的 `KeyDown` 处理（判 `KeyModifiers.Shift` 放行）——两种做法择一，但 T04 必须手测"Enter 发送 / Shift+Enter 换行"通过。

### 7.5 取消与生命周期语义

| 场景 | 语义 |
|------|------|
| 事件泵 | `ChatViewModel` 持 `_pumpCts`；`SelectSessionAsync`/`NewSessionAsync`/删除当前会话 → 取消旧泵再起新泵 |
| `SubscribeEventsAsync` 的 `ct` | 取消 → 枚举结束、channel 释放；后端同时取消该会话旧订阅（单订阅语义） |
| `StopTurnAsync` | 取消脚本 `Cts` → runner 补发 `turn.end(Stopped)` → channel 完成 |
| 审批等待 | `approvalTcs.Task.WaitAsync(options.ApprovalTimeout, timeProvider, ct)`；超时 → Deny；`ct` 取消 → 视为停止（不补 `approval.resolved`） |
| 会话删除 | 取消该会话运行中轮次，移除字典项 |
| 设置保存 | 文件极小，可同步；异常吞掉 + `Trace.WriteLine` |

### 7.6 错误处理映射

| 来源 | 用户可见行为 |
|------|--------------|
| `SendMessageAsync` → `BadRequest` | 输入卡下方行内提示 + 发送键复位 |
| `SendMessageAsync` → `TurnRunning` | 同上（正常时按钮已禁用，属兜底） |
| `GetSessionAsync` → `NotFound` | 提示 + 清 `ActiveSessionId` 回 Hero |
| `ResolveApprovalAsync` → `ApprovalClosed` | 静默（卡片已禁用态）+ `Trace` |
| `StopTurnAsync` → `NotFound` | 静默 |
| 事件流内 `ErrorEvent` | 追加 `ErrorRowViewModel`（`请求出错` + message + code） |
| 事件流异常终止 | `GetSessionAsync` 全量刷新兜底 + `IsRunning=false`（PRD §5.7） |
| 其它未预期 | `ShellViewModel.ErrorMessage`（顶部错误条）+ `Trace` |

### 7.7 文案与时间

- 中文文案集中在 `Services/Copy.cs`（View/VM 不硬编码中文）；PRD §4.6 为基线，补充键：`已中断`、`处理中`、`重试`、`复制`、`设置`、`返回`、`外观`、`通用`、`主题`、`正文字号`、`模型`、`数据源`、`版本`、窗口标题后缀。
- 时间：`UpdatedAt` 为 `DateTimeOffset`；侧栏行尾 `HH:mm`（当日）/`昨天`/`MM/dd`；运行态 `m:ss`；审批倒计时剩余整秒。
- 无时区/日期库，手写在各 VM 内。

### 7.8 自检命令（交付前必跑）

```bash
# 1) 颜色字面量只允许出现在 Tokens.axaml / Metrics.axaml（字标文件只有 path 数据，无颜色）
grep -rnE "#[0-9A-Fa-f]{3,8}\b|rgba?\(" src/HmiBuilder --include=*.axaml --include=*.cs \
  | grep -v "Styles/Tokens.axaml" | grep -v "Styles/Metrics.axaml" \
  | grep -v "Controls/BrandWordmark.cs" | grep -v "Controls/FishLogo.cs"
# 期望：无输出

# 2) 具体实现类型只允许出现在 Bootstrapper.cs
grep -rn "ScriptedHarnessBackend" src/HmiBuilder --include=*.cs --include=*.axaml

# 3) Core 不得引用 Avalonia
grep -rn "Avalonia" src/HmiBuilder.Core || echo OK

# 4) csproj 不得写 Version
grep -rn "Version=" src tests --include=*.csproj || echo OK

# 5) 每个 axaml 都有 x:DataType 或 x:CompileBindings
grep -rL "x:DataType\|x:CompileBindings" --include=*.axaml src/HmiBuilder
```

### 7.9 UI / VM 硬边界（评审会查）

- `Views/*.axaml` 不含 `IHarnessBackend`、`ScriptedHarnessBackend`、`HarnessException`。
- `ViewModels/*` 不含 `Avalonia.Controls` 类型，除 `Dispatcher`、`DispatcherTimer`、`DispatcherPriority`（允许）。
- `Services/Copy.cs` 无逻辑；`Services/*` 不引用 `Views`。
- ViewModel 只 `using HmiBuilder.Core.Abstractions / Models / Events / Errors`，不 `using ...Mock`。

---

## 8. 风险与对策（Avalonia 差异项全覆盖）

| # | 风险 | 影响 | 对策 |
|---|------|------|------|
| R1 | **滚动条皮肤（P1-8）**：Fluent `ScrollBar` 模板把 thumb 画刷写在模板里（Template 优先级高于 Style Setter），`Style Selector="ScrollBar /template/ Thumb"` 改不动 | 5px 皮肤不生效 | D18：自定义 `ControlTheme`（`x:Key="{x:Type ScrollBar}"`）放 `App.Resources` 覆盖隐式主题；模板含 `Track`+`Thumb`（竖/横两态），`Width=5`、圆角 2.5、`:pointerover` 换 hover 键。**回退**：保留 Fluent 滚动条并登记差异（不在 PRD §6 硬验收项） |
| R2 | **输入框模板**：`TextBox` 必须含 `PART_TextPresenter` 才能输入/选择 | 输入失效 | 自定义 ControlTheme 必须写 `TextPresenter x:Name="PART_TextPresenter"`（`Text="{TemplateBinding Text, Mode=TwoWay}"`）+ 水印 `TextBlock`（`IsVisible` 由 `StringConverters.IsNullOrEmpty(Text)` 驱动）。**回退**：Fluent TextBox + 覆盖 `Background/BorderThickness/Padding` 并关掉 `:pointerover`/`:focus` 视觉（可能 1px 残留） |
| R3 | **无 CSS container query / clamp**，列宽需自算 | 列宽与输入卡错位 | D11 公式 + `ChatView.SizeChanged`（`AttachedToVisualTree` 也要算一次）；Headless 断言 1440 → 742/774 |
| R4 | **`Application.Resources` 顶层同名键会遮蔽 ThemeDictionaries** | 换肤部分失效 | 颜色键只在 `Tokens.axaml` 的 ThemeDictionaries；顶层 `Resources` 只在运行时写字号键（不与颜色键重名）。Headless 用 `TryFindResource(key, ThemeVariant.Dark, out _)` 断言 |
| R5 | **无 `backdrop-filter`**，且 **Avalonia 12 无 `BlurEffect` 类**（11.x API 已改：`Visual.Effect` 为 `IEffect`，可见类型 `Avalonia.Media.Immutable.ImmutableBlurEffect`） | 菜单观感偏差 | 主方案＝半透明底 `#B3FCFDFE`（深 `#B32C2C2E`）+ `dsw-elevation-prominent` + 圆角 16，**不依赖模糊**即可交付；可选增强：确认 `ImmutableBlurEffect { Radius = 24 }` 可在 XAML 赋值后**只对 Popup 的 1 个 `Border`** 使用（GPU 离屏，禁止大面积）；同一时刻只允许 1 个 Popup 打开；差异登记到 README |
| R6 | **字体**：无 SF/PingFang 等价 webfont；Linux 缺 CJK | 字形/度量偏差 | Inter（拉丁）+ `FontManagerOptions.FontFallbacks`（PingFang SC / Microsoft YaHei / Noto Sans CJK SC）；关键高度全部写死 px；若 `DefaultFamilyName` 未生效（用 `FontManager.Current.DefaultFontFamily` 自检），退化为平台系统族 |
| R7 | **`tabular-nums`**：`FontFeatures` 依赖字体支持 | 计时/时间数字跳动 | `TextBlock FontFeatures="tnum"`（解析失败则退化为等宽字体族）；只对 12/18、13/20 的数字文本用 |
| R8 | **xunit 版本冲突**：任务书写 `xunit 2.9.x`，`Avalonia.Headless.XUnit 12.0.4` 依赖 `xunit.v3` | 还原/编译失败 | 采用 **xunit.v3 3.2.2**（§0/§6）；测试工程 `OutputType=Exe`；`dotnet test` 若因 VSTest 适配器异常失败 → 回退 `dotnet run --project tests/HmiBuilder.Tests`（v3 自带 console runner），验收以"其一全绿"为准。已报备主理人 |
| R9 | **编译绑定默认开启**：漏写 `x:DataType` 编译期报错 | 编译失败 | §7.3 + §7.8 自检第 5 条；`DataTemplate` 必须 `x:DataType` |
| R10 | **Headless 限制**：`UseHeadlessDrawing=true` 时 `CaptureRenderedFrame()` 返回 null，无真实输入 | 无法截屏/像素断言 | 冒烟只断言逻辑与资源（`TryFindResource`、VM 状态、`Window.Title`、`SidebarWidth`）；需截图时改 `.UseSkia()` + `UseHeadlessDrawing=false`；输入模拟用 `HeadlessWindowExtensions`（`MouseDown`/`KeyTextInput`），非本阶段必需 |
| R11 | **Headless Dispatcher**：`Post` 回调不会自动执行 | 用例"什么都没发生" | 用例内 `Dispatcher.UIThread.RunJobs()` 或 `await Task.Delay(1)` + `RunJobs()`；`[AvaloniaFact]` 本身跑在 UI 线程 |
| R12 | **Headless 下 App 不建窗**：`SetupWithoutStarting()` 时 `ApplicationLifetime == null` | 自动开窗分支 NRE | `App.axaml.cs` 用 `if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)` 守卫；测试自行 `new MainWindow{DataContext=vm}` + `Show()` |
| R13 | **无虚拟化 + 每 delta 重建 Markdown** | 长文本 jank | `MarkdownPresenter` 50ms 合并重建；剧本 ≤4s、节点 ≤20；`Text` 相同则跳过；不引入虚拟化（PRD 假设 6） |
| R14 | **`FakeTimeProvider` 与审批超时**：`WaitAsync(timeout, timeProvider, ct)` 需推进时钟 | 超时用例挂死 | 流程：收到 `approval.request` 后 `provider.Advance(120s)`，再继续收集到 `approval.resolved(Deny)` + `turn.end`；超时用例用 `ChunkDelayMs=0` |
| R15 | **审批超时与点击竞态** | 卡片状态不一致 | 后端唯一裁判：超时先落 `Decision=Deny` 并广播 `approval.resolved`；后到的 `ResolveApprovalAsync` 抛 `ApprovalClosed`，UI 静默 |
| R16 | **`Popup` 在 headless 不可见** | 菜单用例不可断言 | 只断言 VM（`IsMenuOpen`、`SelectedModelId`）；渲染手测 |
| R17 | **高 DPI**：Avalonia 按 DIP | 尺寸标准不一致 | 1440×900 指 **DIP**；PRD 的 px 直接当 DIP；QA 同窗口尺寸截图比对 |
| R18 | **`BoxShadows` 不能绑动态画刷**（0.5px 描边色） | elevation 换肤不完整 | `dsw-elevation-soft/prominent` 放 `ThemeDictionaries`（浅/深各一份，颜色写进阴影串，属例外清单）；已在 §3.6 标注 |
| R19 | **`CornerRadius` 资源不能当 double**（正圆需 宽/2） | 圆形按钮变方 | 圆形按钮在 `Buttons.axaml` 写死 `CornerRadius="16"`（32 宽）/`"14"`（28 宽），不从 `dsw-radius-*` 取 |
| R20 | **CPM 漏声明 → NU1008**；离线还原 | 编译失败 | §6 表登记全部包；`nuget.config` 只留 nuget.org；`dotnet restore` 必须离线成功（T01 验收） |
| R21 | **可空/未用字段警告**（`[ObservableProperty]` 字段、`required` DTO） | "0 警告"目标被打破 | 字段给默认值（`= ""` / `= null`）；`ChatNodeDto` 用 `required`；不开 `TreatWarningsAsErrors`，但验收人工确认 0 警告 |
| R22 | **Core 与 UI 重复定义 `SettingsDto`** | 契约漂移 | UI 直接用 Core 的 `SettingsDto`/`SettingsPatch`，不建镜像类型 |
| R23 | **`ItemsControl` 不含 `ScrollViewer`** | 滚动条皮肤看不到 / 跟随尾部失效 | `ScrollViewer`（`Name=StreamScroll`）显式包住 `ItemsControl`；`ScrollChanged` 用它的 `Offset/Extent/Viewport` |

### 8.1 与 PRD 的偏离 / 补充（均向后兼容，需主理人确认）

| # | 项 | 说明 |
|---|----|------|
| Δ1 | `ScriptedBackendOptions`（Core 新增公共类型） | PRD §5.5 未定义延时参数；为秒级单测而加，默认值保持 PRD 节奏（35ms / 2–6 字 / 120s） |
| Δ2 | 默认 `ThemeMode.Light`、默认模型 `deepseek-v3` | PRD 未指定默认主题；取 Light 保证首屏配色可比对（PRD §6 配色基准），可随时在设置页切换 |
| Δ3 | 默认工作区名 `工作区`（PRD §5.5 原文） | 与分组头文案相同；改名只需改 `MockSeed` 一处 |
| Δ4 | **xunit.v3 3.2.2 取代 xunit 2.9.x** | 技术必需（§0、R8） |
| Δ5 | `SettingsCoordinator` / `ClipboardService` / `ISettingsStore` | PRD §5.6 只提"等"；为把"设置读写 + 应用 + 落盘"收在一处而新增，属 UI 侧服务，不动 Core 契约 |
| Δ6 | P2 全项不做（右侧栏/计划卡/Todo/ContextMeter/Toast/会话搜索/附件面板） | `AppFrame` 只两列（侧栏 + 主列）；`+` 按钮保留视觉与点击态但无行为（PRD §7.8 允许） |
| Δ7 | 不建 `Assets/` 目录 | 图标 = `StreamGeometry` 资源，字标 = 代码 `Render()`（PRD §7.4 允许） |
| Δ8 | macOS 设置文件显式用 `~/Library/Application Support/HmiBuilder/` | 与 PRD §5.6 一致（`.NET` 的 `SpecialFolder.ApplicationData` 在 macOS 会落到 `~/.config`） |
| Δ9 | 菜单"背景模糊"降级为可选 | Avalonia 12 已移除 `BlurEffect` 类（PRD §5.7 写的近似方案基于 11.x 认知）。主方案改为半透明底 + `dsw-elevation-prominent`（**必然可交付**）；`ImmutableBlurEffect` 若 XAML 可用再叠加。视觉差异已登记（PRD §4.4 对菜单允许近似） |
| Δ10 | `Avalonia.Themes.Fluent` 的滚动条/输入框**换 ControlTheme**（而非改样式） | Fluent 的模板内写死画刷与边框（Template 优先级 > Style）；见 R1/R2，带显式回退 |

### 8.2 验收对照（PRD §6 → 落点）

| 维度 | 落点 |
|------|------|
| 启动 | §1.4 启动顺序、`Program.cs`；无端口/无网络（Core 无网络包引用） |
| 布局 | D9/D10 + §3.7 + `ShellView`/`SidebarView`/`ChatView` |
| 配色 | §3.6 键表（PRD §4.2 全量）+ `ThemeDictionaries`；Headless `TryFindResource(…, ThemeVariant.Dark)` |
| 排版 | §3.6 字号联动（C#）+ `Base.axaml` `TextBlock` 默认 14/24；标题阶梯在 `MarkdownPresenter`/设置页字面量 |
| 组件几何 | §3.7 速查表（20+ 项） |
| 视觉状态 | §3.5 事件表 + T04 验收点 + `MockScripts` 4 剧本 + `/error` |
| 交互 | §4.1–§4.6 时序图 + 快捷键 D22 |
| 契约 | §3.1 逐字 + §3.2 语义 + F83–F87 测试 |
| 测试 | F83–F87（Core）+ F88（设置）+ F89/F90（Headless） |
| 跨平台 | §1.9；macOS 实跑，Win/Linux 保证 `dotnet build` |
| 主题持久化 | `JsonSettingsStore` + §1.4 步骤 2–3 + §4.6 |
