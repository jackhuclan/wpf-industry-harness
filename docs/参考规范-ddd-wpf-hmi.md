# 参考规范清单：ddd-wpf-hmi 代码管理规范（证据提取）

- 参考仓库：`https://github.com/jackhuclan/ddd-wpf-hmi`
- 分析基线：`main` 分支，提交 `9a8cbbd`（仓库仅有 1 个提交，2026-11-21，作者 hujinping）
- 分析方式：只读克隆后逐文件核对。仓库共 83 个受控文件：50 个 `.cs`、8 个 `.xaml`、6 个 `.csproj`、2 个 `.props`、1 个 `.slnx`、1 个 `.yml`、1 个 `appsettings.json`、3 个 Markdown（`README.md`、`AGENTS.md`、`docs/需求规格说明书.md`）及 `.editorconfig`、`.gitignore`、`nuget.config`
- 标注约定：
  - ✅ **成文规则**：有配置文件、文档或明确注释依据
  - ⚠️ **仅示例/单一样本**：仓库中出现过该写法，但无强制声明或只有 1 个样本
  - ❌ **无法确认**：仓库中无依据或明确缺失

> 本清单只记录该参考仓库中的可确认事实，不代表对当前 Avalonia 项目的强制要求。

---

## 1. 目录结构

| 编号 | 规则 | 证据 | 状态 |
|---|---|---|---|
| D1 | 仓库根固定放置「解决方案级文件」：`.editorconfig`、`Directory.Build.props`、`Directory.Packages.props`、`nuget.config`、`HmiSolution.slnx`、`.gitignore`、`README.md`、`AGENTS.md` | `HmiSolution.slnx` 的 `/Solution Items/` 分组；`AGENTS.md` §1 | ✅ |
| D2 | 顶层三分区：`src/`（源码项目）、`tests/`（测试项目）、`docs/`（文档） | `AGENTS.md` §1、§2.1–2.3；磁盘实际结构 | ✅ |
| D3 | 解决方案为唯一入口，格式 `.slnx`；一级分组固定为 `/Solution Items/`、`/src/`、`/tests/`，注释明确「不再新增一级分组」 | `HmiSolution.slnx` 注释；`AGENTS.md` §5 | ✅ |
| D4 | 每个项目一个目录：`src/<Project>/<Project>.csproj`、`tests/<TestProject>/<TestProject>.csproj` | 磁盘结构；`HmiSolution.slnx` | ✅ |
| D5 | 新增项目必须同时改两处：磁盘目录 + `slnx` 对应分组；漏改会导致 CI 不编译该项目 | `AGENTS.md` §5 | ✅ |
| D6 | `docs/` 只放需求规格、实施计划、验收清单、性能/稳定性报告、作业手册；不放代码与构建产物 | `AGENTS.md` §2.3 | ✅ |
| D7 | CI 配置放 `.github/workflows/ci.yml` | `AGENTS.md` §1；实际仅此 1 个 workflow | ✅ |
| D8 | `.gitignore` 排除：构建产物 `bin/ obj/ artifacts/ release/ output/`；IDE `.vs/ .idea/ *.user *.suo`；本地 AI 工作区 `.workbuddy/`；本地配置 `config.json`；运行数据 `logs/ sessions/`；日志 `*.log *.binlog` | `.gitignore` | ✅ |
| D9 | `docs/` 下文档文件名用中文（如 `需求规格说明书.md`） | 实际文件名 | ⚠️ 仅 1 个样本 |

**缺失/无法确认**：仓库无 `LICENSE` 文件（仅 `Directory.Build.props` 声明 `PackageLicenseExpression=MIT`）；无 `CONTRIBUTING.md`、`CHANGELOG.md`、`.gitattributes`、`CODEOWNERS`、PR/Issue 模板、`packages.lock.json`。

---

## 2. 文件与目录命名

| 编号 | 规则 | 证据 | 状态 |
|---|---|---|---|
| N1 | 工程命名 `Hmi.<层>`；测试工程 `Hmi.<被测层>.Tests`，一个被测项目对应一个测试工程 | `AGENTS.md` §2.2；6 个 `.csproj` 文件名 | ✅ |
| N2 | 命名空间与目录一致（`Hmi.Domain.Alarms` ↔ `src/Hmi.Domain/Alarms`），使用文件作用域命名空间（`namespace Hmi.Domain.Alarms;`） | `AGENTS.md` §3；`.editorconfig`（`csharp_style_namespace_declarations = file_scoped`）；样例 `Alarm.cs` 等 | ✅ |
| N3 | Domain 按四个限界上下文分目录：`Alarms/`、`Devices/`、`Recipes/`、`WorkOrders/`；领域事件放各自 `Events/` 子目录；仓储契约 `I<Name>Store.cs` 放上下文目录根 | `src/Hmi.Domain/**` 文件清单；`AGENTS.md` §2.1 | ✅ |
| N4 | Application 分目录：`Commands/`（`Commands.cs` 集中多个命令/查询 record）、`Handlers/`（`<Aggregate>Handlers.cs`）、`Messages/`（`UiMessages.cs`）、`Services/`（`I<Capability>Service.cs`）、`Configuration/`（`AppOptions.cs`） | `src/Hmi.Application/**` | ✅（结构）/ ⚠️（具体文件名仅 1 组样本） |
| N5 | Infrastructure 分目录：`Communications/`、`Configuration/`、`Messaging/`、`Stores/`（`InMemoryStores.cs`）、`Sync/`；DI 入口为 `DependencyInjection.cs`（`AddHmiInfrastructure`） | `src/Hmi.Infrastructure/**` | ✅ |
| N6 | ViewModels 命名：`ShellViewModel.cs`、`<Page>ViewModel.cs`、`ViewModelBase.cs`、`GlobalUsings.cs`；`ViewModelBase.cs` 同时定义 `ViewModelBase`、`NavigationItem`、`INavigationService`、`NavigationService` | `src/Hmi.ViewModels/**` | ⚠️ 示例；一个文件多类型，无规则禁止 |
| N7 | WPF 命名：`Views/<Page>View.xaml` + `.xaml.cs`；`Controls/<Name>Control.xaml(.cs)`；`Styles/Styles.xaml`；`App.xaml(.cs)`、`MainWindow.xaml(.cs)`、`AssemblyInfo.cs`、`appsettings.json` | `src/Hmi.Wpf/**` | ✅（结构）/ ⚠️（模式为样例） |
| N8 | 测试：目录按被测区域分（`Alarms/`、`Devices/`、`WorkOrders/`）；文件 `<Aggregate>Tests.cs`；命名空间 `Hmi.Domain.Tests.<Area>`；共 17 个 `[Fact]` | `tests/Hmi.Domain.Tests/**`；`README.md` 测试矩阵 | ⚠️ 单一样本 |
| N9 | 命名后缀：领域事件 `*Event`；UI 消息 `*Message`；命令 `*Command`；查询 `*Query` | `AGENTS.md` §3；`Commands.cs`、`UiMessages.cs`、`Events/*` | ✅ |
| N10 | 字段命名：私有/内部字段 `_camelCase`；常量 PascalCase | `.editorconfig`（`camel_case_underscore_style` / `pascal_case_style`）；`AGENTS.md` §3 | ✅ |
| N11 | 静态只读字段：`AGENTS.md` §3 称「静态只读字段使用 PascalCase」，样例 `GridBrush`、`TickBrush`（private static readonly）为 PascalCase；但 `.editorconfig` 又对 private/internal static 字段偏好 `_camelCase`——**两处规则存在表述张力** | `AGENTS.md` §3；`RealtimeChartControl.xaml.cs`；`.editorconfig` | ⚠️ 建议以 `AGENTS.md` + 现有样例为准，规范本身不一致 |
| N12 | 避免 `Application` 简写：在 `Hmi.*` 命名空间下与 `Hmi.Application` 冲突，须写 `System.Windows.Application` | `AGENTS.md` §3；`App.xaml.cs` 注释与声明 | ✅ |
| N13 | 测试方法命名 `Subject_condition_expectation`（下划线分段，如 `Acknowledge_is_idempotent_and_records_timestamp`） | `AlarmTests.cs` 等 17 个用例 | ⚠️ 仅示例 |

---

## 3. 分层组织与依赖方向

### 3.1 项目职责（`AGENTS.md` §2.1 + 实测 `.csproj`）

| 项目 | 目标框架 | 职责 | 禁止 |
|---|---|---|---|
| `Hmi.Domain` | `net10.0` | 设备/告警/工单/配方四上下文实体、领域事件、仓储契约 | 引用 UI、DI 或序列化框架类型；MediatR 契约除外 |
| `Hmi.Application` | `net10.0` | CQRS 命令/查询/处理器、配置契约、UI 消息契约 | 引用 WPF/Windows 类型 |
| `Hmi.Infrastructure` | `net10.0` | 采集循环、模拟数据源、内存仓储、Outbox、配置服务、DI 注册 | 承载业务规则（应下沉到 Domain/Application） |
| `Hmi.ViewModels` | `net10.0-windows`（`UseWPF=true`） | 页面视图模型、导航服务、UI 线程封送 | 承载领域规则或直接读写配置文件 |
| `Hmi.Wpf` | `net10.0-windows`（`WinExe`，`UseWPF=true`） | 主窗口、页面、样式、原生绘图控件、启动装配 | 承载可复用领域逻辑 |
| `Hmi.Domain.Tests` | `net10.0`（`IsPackable=false`） | 领域规则单测 | 被 `src/` 引用 |

### 3.2 实际依赖矩阵（逐 `.csproj` 核对）

| 项目 | ProjectReference | PackageReference |
|---|---|---|
| `Hmi.Domain` | — | MediatR |
| `Hmi.Application` | Hmi.Domain | CommunityToolkit.Mvvm、MediatR |
| `Hmi.Infrastructure` | Hmi.Domain、Hmi.Application | CommunityToolkit.Mvvm、MediatR、Microsoft.Extensions.Configuration.Json、Microsoft.Extensions.DependencyInjection、Microsoft.Extensions.Options.ConfigurationExtensions、Serilog |
| `Hmi.ViewModels` | Hmi.Domain、Hmi.Application | CommunityToolkit.Mvvm、MediatR |
| `Hmi.Wpf` | Hmi.Domain、Hmi.Application、Hmi.Infrastructure、Hmi.ViewModels | Microsoft.Extensions.Configuration.Json、Microsoft.Extensions.DependencyInjection、Serilog.Sinks.File |
| `Hmi.Domain.Tests` | Hmi.Domain | Microsoft.NET.Test.Sdk、xunit、xunit.runner.visualstudio |

- 依赖方向声明：`Wpf → ViewModels → Application → Domain`，`Infrastructure → Application → Domain`；**禁止反向引用**（`AGENTS.md` §2.1）。
- 实测无反向引用（如 `Domain`/`Application` 均不引用 `Infrastructure`/`ViewModels`/`Wpf`）。
- `Domain` 引用 MediatR 是文档明示的例外（「MediatR 契约除外」）。

### 3.3 归属判定顺序（`AGENTS.md` §2.1）

1. 业务规则 / 状态机 / 领域事件 → `Domain`
2. 用例编排、命令查询、UI 消息契约 → `Application`
3. 设备协议、存储、后台服务、配置加载 → `Infrastructure`
4. 只服务某个页面的状态 → `ViewModels`（必须依赖 WPF 时留此层，否则下沉 `Application`）
5. 页面 / 控件 / 样式 / 资源 → `Wpf`

### 3.4 实测实现模式（样例事实）

| 编号 | 模式 | 证据 | 状态 |
|---|---|---|---|
| L1 | 组合根在 `App.OnStartup`：Serilog → `ConfigurationBuilder`（`appsettings.json`，`reloadOnChange: true`）→ `ServiceCollection` → `AddHmiInfrastructure(configuration)` → 注册导航/各 VM/MainWindow → 构建 `ServiceProvider` → 注册四个页面懒加载 → 灌配置到仓储 → `MainWindow.Show()`；`App.Services` 为静态 `IServiceProvider` | `App.xaml.cs` | ⚠️ 样例 |
| L2 | DI 生命周期：仓储/服务/各页面 VM 为 Singleton；`MainWindow` 为 Transient | `App.xaml.cs` | ⚠️ 样例 |
| L3 | WPF View 定位：`App.xaml` 中 `DataTemplate DataType={x:Type vm:XxxViewModel}` → `views:XxxView`；`ShellViewModel.CurrentViewModel` 绑定内容 | `App.xaml`、`ShellViewModel.cs` | ⚠️ 样例 |
| L4 | MVVM：CommunityToolkit.Mvvm；`ViewModelBase : ObservableObject`；`partial class` + `[ObservableProperty] private T _field;`；`IRelayCommand` 在构造函数中赋值；`WeakReferenceMessenger` + 固定 token `HmiMessages.Token = "hmi-ui"` | `ShellViewModel.cs`、`ViewModelBase.cs` | ⚠️ 样例 |
| L5 | CQRS：命令/查询为 `sealed record ... : IRequest<T>`，处理器放 `Application/Handlers/`；`AddMediatR` 扫描处理器程序集 | `Commands.cs`、`AlarmHandlers.cs`、`DependencyInjection.cs` | ⚠️ 样例 |
| L6 | 配置契约：`appsettings.json` 置于 `Hmi.Wpf` 并 `CopyToOutputDirectory=PreserveNewest`；`IConfigService.Current` 提供 `AppOptions` | `Hmi.Wpf.csproj`、`README.md`、`App.xaml.cs` | ⚠️ 样例 |
| L7 | 日志：Serilog 文件日志 `logs/hmi-.log`，按天滚动、保留 7 份 | `App.xaml.cs` | ⚠️ 样例 |
| L8 | 测试规则：测试工程不得被 `src/` 引用；测试数据不写仓库；涉及 WPF 的用例须遵守 STA 宿主约定 | `AGENTS.md` §2.2 | ✅（规则）/ ❌ 无 WPF 测试样例，STA 具体做法无法确认 |

---

## 4. 代码风格（`.editorconfig` + `AGENTS.md`）

### 4.1 基础格式

| 编号 | 规则 | 配置 |
|---|---|---|
| S1 | 默认：`charset=utf-8`、`indent_style=space`、`indent_size=4`、`insert_final_newline=true`、`trim_trailing_whitespace=true` | `.editorconfig` `[*]` |
| S2 | XML/csproj/props/xml/yml 等：`indent_size=2` | `.editorconfig` 对应 section |
| S3 | **全局未设置 `end_of_line`**（仅 `_AssemblyInfo.cs` 等生成代码为 `crlf`、`*.sh` 为 `lf`、`*.cmd/*.bat` 为 `crlf`） | ❌ 全局换行符策略无法确认 |
| S4 | 所有大括号换行（Allman）：`csharp_new_line_before_open_brace = all`，且 `else`/`catch`/`finally`、对象初始化器成员、匿名类型成员、查询子句均另起一行 | `.editorconfig` |
| S5 | 一律使用大括号：`csharp_prefer_braces = true`；`AGENTS.md` §3「所有 if/foreach 一律使用大括号，即使只有一条语句」 | ✅ |
| S6 | 缩进：块内容缩进 `true`，大括号不缩进 `false`，switch 标签缩进，`label` 比当前少一级 | `.editorconfig` |

### 4.2 语法偏好

| 编号 | 规则 | 配置/依据 |
|---|---|---|
| S7 | 修饰符顺序：`public, private, protected, internal, static, extern, new, virtual, abstract, sealed, override, readonly, unsafe, volatile, async` | `.editorconfig`（suggestion） |
| S8 | `using` 放命名空间外（`outside_namespace`），`System.*` 置顶，其余按字母序 | `.editorconfig`（suggestion） |
| S9 | 文件作用域命名空间（`file_scoped`）；IDE0130 命名空间与文件夹匹配（suggestion） | `.editorconfig` |
| S10 | 显式类型优先：`csharp_style_var_for_built_in_types = false`、`var_when_type_is_apparent = false:none`、`var_elsewhere = false`（suggestion 级；样例中仍可见 `var`） | `.editorconfig` + 样例 |
| S11 | 不使用 `this.` / 类型名限定（字段/属性/方法/事件均 `false:suggestion`） | `.editorconfig` |
| S12 | 使用预定义类型关键字（`int`/`string` 等），成员访问同理 | `.editorconfig` |
| S13 | 表达式体成员：方法/构造/运算符/属性/索引器/访问器/lambda/本地函数均偏好 `=>`（`true:silent`） | `.editorconfig` |
| S14 | 其他偏好：对象/集合初始化器、空合并、空传播、条件表达式、模式匹配、throw 表达式、条件委托调用、switch 表达式、`readonly` 字段、主构造函数（suggestion） | `.editorconfig` |
| S15 | 空格：逗号后加、逗号前不加；二元运算符两侧加；控制流关键字后加空格；类型转换后不加；括号/方括号内侧不加空格 | `.editorconfig` `csharp_space_*` |
| S16 | 分析器严重级别：`IDE0005` suggestion、`IDE0130` suggestion、`CS0219` warning、`CS0168` warning、`CA1050` none、`CA1812` none；生成代码（`_AssemblyInfo.cs` 等）`generated_code=true`、`IDE0005=none` | `.editorconfig` 末尾 |
| S17 | 注释：公开类型与方法使用中文 `/// <summary>`，说明「为什么」而非「是什么」 | `AGENTS.md` §3；样例 `Alarm.cs`、`DependencyInjection.cs` 等 |
| S18 | `GenerateDocumentationFile=false`：不生成 XML 文档文件；注释约定靠人工遵守，不靠编译器强制 | `Directory.Build.props` |

---

## 5. 依赖管理

| 编号 | 规则 | 证据 |
|---|---|---|
| P1 | 集中包管理（CPM）：`ManagePackageVersionsCentrally=true`、`CentralPackageTransitivePinningEnabled=false`、`CentralPackageVersionOverrideEnabled=false`；**所有包版本只在 `Directory.Packages.props`**，各 `csproj` 的 `PackageReference` 只写 `Include` 不写 `Version`；禁止在项目里写 `Version`/`VersionOverride` | `Directory.Packages.props`；`AGENTS.md` §4；`.csproj` 实测 |
| P2 | 包版本按用途分组到带 `Label` 的 `ItemGroup`：「MVVM 与消息总线」「运行时基础设施」「测试」 | `Directory.Packages.props` |
| P3 | 版本号单点：`Directory.Build.props` 的 `<Version>0.1.0</Version>`，同时作用程序集与包；升级只改这一处 | `Directory.Build.props`；`AGENTS.md` §4 |
| P4 | 共享构建元数据统一放 `Directory.Build.props`：`Authors`/`Company`/`Product`/`Description`/`PackageProjectUrl`/`RepositoryUrl`/`RepositoryType`/`Copyright`/`PackageLicenseExpression=MIT`/`Deterministic=true`/`IncludeSourceRevisionInInformationalVersion=true`/`Nullable=enable`/`ImplicitUsings=enable`/`LangVersion=latest` | `Directory.Build.props` |
| P5 | 仓库级 `nuget.config` 清空其余源，仅保留 `nuget.org`（注释：消除 NU1507、CI 与本地一致） | `nuget.config` |
| P6 | `ProjectReference` 用相对路径（仓库中统一写作反斜杠 `..\Hmi.Domain\Hmi.Domain.csproj`） | 各 `.csproj` 实测 |
| P7 | 运行时配置：`appsettings.json` 放 `Hmi.Wpf` 并 `CopyToOutputDirectory="PreserveNewest"` | `Hmi.Wpf.csproj`、`README.md` |
| P8 | 不引入 lock 文件 / 未设 `RestorePackagesWithLockFile` | ❌ 无法确认锁定策略 |

### 当前包版本清单（`Directory.Packages.props`）

| 分组 | 包 | 版本 |
|---|---|---|
| MVVM 与消息总线 | CommunityToolkit.Mvvm | 8.4.2 |
| MVVM 与消息总线 | MediatR | 12.5.0 |
| 运行时基础设施 | Microsoft.Extensions.Configuration.Json | 10.0.0 |
| 运行时基础设施 | Microsoft.Extensions.DependencyInjection | 10.0.0 |
| 运行时基础设施 | Microsoft.Extensions.Options.ConfigurationExtensions | 10.0.0 |
| 运行时基础设施 | Serilog | 4.3.0 |
| 运行时基础设施 | Serilog.Sinks.File | 7.0.0 |
| 测试 | Microsoft.NET.Test.Sdk | 17.12.0 |
| 测试 | xunit | 2.9.2 |
| 测试 | xunit.runner.visualstudio | 2.8.2 |

---

## 6. 构建、CI 与提交/协作

### 6.1 命令与 CI（`.github/workflows/ci.yml`、`README.md`）

| 编号 | 规则 | 证据 |
|---|---|---|
| C1 | 构建/测试统一以 `HmiSolution.slnx` 为入口 | `README.md` |
| C2 | 本地命令：`dotnet restore HmiSolution.slnx` → `dotnet build HmiSolution.slnx -c Release --no-restore` → `dotnet test HmiSolution.slnx -c Release --no-build`；运行：`dotnet run --project src/Hmi.Wpf/Hmi.Wpf.csproj` | `README.md` |
| C3 | CI 触发：`push` 到 `main`/`master` + 所有 `pull_request` | `ci.yml` |
| C4 | CI 运行 `windows-latest`，`actions/checkout@v4`（`fetch-depth: 0`），`actions/setup-dotnet@v4` 装 `10.0.x`；先 `dotnet build HmiSolution.slnx -c Release --nologo` 再 `dotnet test ... --no-build` | `ci.yml` |
| C5 | CI 测试失败时把 `[FAIL]` 行与断言消息转成 `::error::` 注解；步骤名写「0 warning 0 error baseline」 | `ci.yml` |
| C6 | **「0 警告」未在构建配置中强制**：`Directory.Build.props` 无 `TreatWarningsAsErrors`，CI 命令未加 `-warnaserror`——只能确认它是检查清单要求 | ❌ 是否阻断警告无法确认（倾向仅口头要求） |

### 6.2 提交与协作（`AGENTS.md` §6、`README.md`）

| 编号 | 规则 | 证据 |
|---|---|---|
| C7 | 提交信息：**中文 Conventional Commits**，并附版本号尾注 `(x.y.z)`；示例 `refactor(core): 统一代码风格 (0.1.0)`；`README.md` 同述 | ✅ 规则成文 |
| C8 | 实测唯一提交：`refactor: 按 aoi_twin_demo 规范统一工程结构与代码风格 (0.1.0)`（**无 scope**） | ⚠️ 仅 1 个样本，scope 是否必须无法确认 |
| C9 | 版本变更只改 `Directory.Build.props` 一处，且在提交信息里带版本号 | ✅ |
| C10 | 文档与代码同批提交；版本号只改 `Directory.Build.props` 一处 | ✅ |
| C11 | 新增项目/文件检查清单（`AGENTS.md` §6，共 7 条）：①位置符合归属规则与 `Hmi.<层>[.<子域>]` 命名；②目标框架与层一致；③依赖单向无反向引用；④已加入 `slnx` 对应分组；⑤有对应测试（领域规则强制）；⑥`dotnet build ... -c Release` 0 警告 0 错误且 `dotnet test` 全绿；⑦文档与代码同批提交、版本号只改一处、提交信息中文 Conventional Commits + 版本尾注 | ✅ |
| C12 | PR 仅知会触发 CI；评审/合入策略、分支模型、分支命名、提交签名、Issue/PR 模板、CODEOWNERS、CHANGELOG、发布/打 tag 流程 | ❌ 仓库无任何依据，无法确认 |

---

## 7. 可执行检查清单（提交前逐项勾）

- [ ] 根级共享文件都在仓库根目录，且已列入 `slnx` 的 `/Solution Items/`（D1）
- [ ] 新项目放在 `src/` 或 `tests/` 对应目录，并已加入 `slnx` 对应分组；分组名固定为 `/Solution Items/`、`/src/`、`/tests/`（D3、D4、D5）
- [ ] 工程命名 `Hmi.<层>` / 测试工程 `Hmi.<被测层>.Tests`（N1）
- [ ] 命名空间与目录一致、文件作用域声明（N2、S9）
- [ ] 依赖方向单向、无反向引用；`Domain` 不吃 UI/DI/序列化（P/L1）
- [ ] 新代码按「归属判定顺序」5 步放入正确层（§3.3）
- [ ] 私有/内部字段 `_camelCase`；常量 PascalCase（N10；静态只读字段按 AGENTS 用 PascalCase，见 N11 张力）
- [ ] `using` 在 namespace 外、System 置顶（S8）
- [ ] `if`/`foreach` 一律大括号（S5）
- [ ] 文件作用域命名空间 + 4 空格缩进 + UTF-8 + 末尾换行 + 去尾随空白（S1、S9）
- [ ] 包版本只写进 `Directory.Packages.props` 对应 `ItemGroup`；`csproj` 的 `PackageReference` 不写 `Version`（P1、P2）
- [ ] 版本号只改 `Directory.Build.props` 一处（P3）
- [ ] 新增包源一律走 `nuget.config`（仅 nuget.org，P5）
- [ ] 新功能配套测试（测试工程不得被 `src/` 引用，测试数据不入库，P/L8、C11）
- [ ] `dotnet build HmiSolution.slnx -c Release` 0 警告 0 错误 + `dotnet test HmiSolution.slnx` 全绿（C6、C11）
- [ ] 提交信息：中文 Conventional Commits + `(版本号)` 尾注（C7、C9）
- [ ] 文档与代码同批提交（C10）
- [ ] 构建产物/IDE/本地配置/日志不入库（D8）

---

## 8. 无法确认事项汇总

| # | 事项 | 结论 |
|---|---|---|
| 1 | 全局换行符（LF/CRLF） | ❌ `.editorconfig` 未设全局 `end_of_line` |
| 2 | 分支模型、分支命名、合并策略 | ❌ 仓库无文档 / 仅 `main` 一个分支 |
| 3 | PR 评审人、审批规则、CODEOWNERS | ❌ 无 `CODEOWNERS`、无 PR 模板、无文档 |
| 4 | Issue 模板、标签体系 | ❌ 无 `.github/ISSUE_TEMPLATE` |
| 5 | CHANGELOG、发布/打 tag 流程 | ❌ 无 `CHANGELOG`、无 tag、无 release 文档 |
| 6 | 提交签名、作者身份要求 | ❌ 无依据 |
| 7 | Conventional Commits 的 scope 是否必须 | ❌ 唯一提交无 scope，仅 `AGENTS.md` 示例里出现过 `(core)` |
| 8 | 是否强制「0 警告」 | ❌ 无 `TreatWarningsAsErrors`、CI 未加 `-warnaserror` |
| 9 | `docs/` 文档命名规范 | ❌ 仅一个样本 `需求规格说明书.md` |
| 10 | 包版本锁定策略（lock 文件） | ❌ 无 `packages.lock.json`、无 `RestorePackagesWithLockFile` |
| 11 | WPF 层测试的 STA 宿主具体做法 | ❌ 无 WPF 测试样例（仅 `Hmi.Domain.Tests`） |
| 12 | `pgk` 警告/静态分析（无 Roslyn 规则集 / 无 analyzer 包） | ❌ 未见 analyzer 包 |
| 13 | `docs/` 之外的其他文档位置约定（如 README/AGENTS 的更新义务） | ⚠️ 仅 `AGENTS.md` 定义自身用途；无更新流程 |
| 14 | XAML `x:DataType`/设计时绑定标注 | ❌ 仓库 XAML 无命中 |
| 15 | `LICENSE` 文件是否应补 | ❌ 无 LICENSE 文件，但 `Directory.Build.props` 声明 MIT |
