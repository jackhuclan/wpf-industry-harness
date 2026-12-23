# AGENTS.md —— 项目协作规范

本文件是 AI 协作代理（以及任何新加入的工程师）在本仓库工作时的**长期规范**。规则与现有实现和文档保持一致；若与某份 `docs/` 文档冲突，以更具体的文档为准，并回报主理人。

---

## 1. 项目定位与适用范围

本仓库包含两条主线，**共享同一套 `Hmi.Abstractions` 契约/装配层与 Avalonia 前端**：

1. **DeepSeek Harness UI 复刻**（已交付）：一个 `.NET 10 / Avalonia 12 / C# / MVVM` 的本地 AI 对话客户端，复刻 DeepSeek Harness 界面。文档见 `docs/PRD.md`、`docs/ARCHITECTURE.md`、`docs/IMPLEMENTATION.md`、`docs/QA-REPORT.md`。
2. **通用上位机 Agent**（进行中）：在聊天前端之上，演进为「根据需求选插件、自动装配、生成可编译上位机应用」的生成器。文档见 `docs/ARCHITECTURE-HMI-AGENT.md`、`docs/ROADMAP-HMI-AGENT.md`，已落地代码在 `src/Hmi.Abstractions/` 与 `src/HmiBuilder.Core/Skills/`。

**适用范围**：本规范适用于 `src/`、`tests/`、`docs/` 下的全部改动。改造/新增功能时，两条主线的约束都要遵守。

---

## 2. 目录与文件约定

```
HmiBuilder.slnx                  # 解决方案（.slnx 格式）
Directory.Build.props            # 共享元数据（TFM/Nullable/LangVersion/Version/作者/许可证）
Directory.Packages.props         # CPM 集中版本（唯一版本单点）
nuget.config                     # 仅 nuget.org
.editorconfig                    # 代码风格（见 §3）
.gitignore
README.md
AGENTS.md                        # 本文件
docs/                            # 全部设计与过程文档
  PRD.md                         # 需求规格（契约真源）
  ARCHITECTURE.md                # DeepSeek UI 复刻架构（决策 + 文件清单 F01–F91）
  IMPLEMENTATION.md              # 实现说明与自验记录（含增量迭代记录）
  QA-REPORT.md                   # QA 验证报告
  参考规范-ddd-wpf-hmi.md         # 参考仓库工程管理规范证据
  ARCHITECTURE-HMI-AGENT.md      # 通用上位机 Agent 架构（决策 D1–D25）
  ROADMAP-HMI-AGENT.md           # 通用上位机 Agent 分期施工计划
  class-diagram.mermaid          # 类图
  sequence-diagram.mermaid       # 时序图
  archive/                       # 已归档文档（勿照其实现）
src/
  Hmi.Abstractions/              # 上位机 Agent 契约与确定性装配层（零 UI 依赖；NuGet 包 Hmi.Abstractions）
    Contracts/ Bus/ Plugins/     # 运行时契约（数据契约 + 事件总线 + 插件五件套接口）
    Assembly/                    # 装配引擎（装配描述/代码生成/编译流水线/NuGet 解析/落盘与打包）
    Templates/                   # 界面模板契约、模板库与 manifest 加载器
  HmiBuilder.Core/               # DeepSeek Harness 核心逻辑 + 统一技能目录（零 UI 依赖）
    Abstractions/ Models/ Events/ Errors/ Mock/ DeepSeek/ Providers/ Skills/
  HmiBuilder/                    # Avalonia 应用（Views/ViewModels/Services/Styles/Controls/Markdown）
    skills/                      # 应用技能统一目录（技能定义包，见 §4 第 10 条；每个技能一个子目录 + SKILL.md）
  plugins/                       # 通用能力插件（Hmi.Plugin.*，源码入库，可跨客户复用；见 §4 第 9 条）
templates/
  host-skeleton/                 # 宿主骨架模板（独立维护，与 agent 工程分离，见 §4 第 8 条）
tests/
  HmiBuilder.Tests/              # xunit.v3 测试（Core/ Headless/ Static/ Support/）
artifacts/                       # 打包产物（*.nupkg，不入库，见 .gitignore）
projects/                        # 客户项目目录（插件源码入库；产物不入库，见 .gitignore + §4 第 7/8 条）
  {项目名称}/                     # 每个客户项目一个子目录（{项目名称} 为占位符）
    plugins/                     # 该客户项目的定制插件（Hmi.Plugin.*，源码入库）
    output/{版本}/               # 该项目完成装配后编译生成的产物（{版本} 为占位符，不入库）
```

**依赖方向（禁止反向）**：`HmiBuilder → Hmi.Abstractions + HmiBuilder.Core`；`HmiBuilder.Tests → 全部`；`HmiBuilder.Core → Hmi.Abstractions`；`Hmi.Abstractions → 无项目引用（仅 BCL + NuGet.Protocol/Packaging）`。插件工程 `Hmi.Plugin.* → Hmi.Abstractions`；宿主 `HmiBuilder.Host → Hmi.Abstractions`（NuGet 包）。

**`Hmi.Abstractions` 子命名空间**（通用上位机 Agent 地基）：
- `Hmi.Abstractions.Contracts` — 核心数据契约（强类型 interface + 枚举）
- `Hmi.Abstractions.Bus` — 事件总线 + topic 约定
- `Hmi.Abstractions.Plugins` — 插件五件套接口
- `Hmi.Abstractions.Assembly` — 装配引擎（装配描述/代码生成/编译/解析/落盘）
- `Hmi.Abstractions.Templates` — 界面模板契约与模板库

**`HmiBuilder.Core.Skills`**：统一技能目录（目录定义型发现/解析/校验 + 代码型 `IDomainSkill`/`ScadaSkill`）。

---

## 3. 代码风格

遵守 `.editorconfig`（已配置）：4 空格缩进、`charset=utf-8`、`end_of_line=lf`、`insert_final_newline=true`、文件作用域命名空间（`file_scoped`）、Allman 大括号（`csharp_new_line_before_open_brace = all`）、一律大括号（`csharp_prefer_braces`）。

补充约定：

- **命名空间**：文件作用域命名空间；Core 用 `HmiBuilder.Core.*`，App 用 `HmiBuilder.*`，测试用 `HmiBuilder.Tests.*`。
- **record 优先**：DTO 用 `sealed record`；需要可选/默认值用位置参数默认值（如 `SettingsPatch`）。
- **契约用 interface，实现用 sealed class**：`IHmiData` 等契约接口；`InMemoryEventBus`、`PluginManifest` 等实现 `sealed`。
- **中文 XML 文档注释**：公开契约/接口/枚举必须有中文 `///` 说明（含边界语义，如「ct 必须被尊重」）。
- **零裸色值**：`src/HmiBuilder` 除 `Styles/Tokens.axaml`（唯一颜色定义处）与 `Styles/Metrics.axaml`（阴影字符串）外，任何 `.axaml`/`.cs` 不得出现 `#RRGGBB` / `rgb()` / `new SolidColorBrush(...)`；一律 `{DynamicResource dsw-…}`。
- **CPM**：`PackageReference` 不写 `Version`；新包必须先在 `Directory.Packages.props` 声明。
- **字符串**：仅用 ASCII 直引号 `"` `'` 作代码语法；自然语言（注释、文案）用中文全角标点。

---

## 4. 架构硬约束（不可违反）

1. **Core 零 UI 依赖**：`HmiBuilder.Core` 不引用 Avalonia、不引用 App 工程。
2. **UI 只依赖契约**：View/VM 只依赖 `IHarnessBackend` + DTO + 事件 record；`ScriptedHarnessBackend` 只在 `Bootstrapper.cs` 组合根出现一次。
3. **契约真源是 PRD**：`docs/PRD.md` §5 为契约真源；`ARCHITECTURE.md` §3 是落地副本，冲突以 PRD 为准并回报。
4. **编译绑定**：Avalonia 编译绑定默认开启，每个 `.axaml` 必须声明 `x:DataType`（`Styles/*.axaml` 资源文件豁免）。
5. **通用上位机 Agent 的铁律**（来自 `ARCHITECTURE-HMI-AGENT.md`）：
   - LLM 只做「理解 + 提问 + 填 schema」，**不生成业务逻辑代码**；
   - 装配代码零逻辑（声明式 `AddPlugin<...>`）；
   - 插件 = NuGet 包 = 五件套（代码 + manifest + README + 默认配置 + 契约声明）；
   - V1 只做 SCADA 类，视觉放二期（独立 DAG 引擎）。
6. **插件发布强制验证**：每个插件新增/改动后，必须完成「打包 → 发布到私有源 → 真实拉包」三步骤（见 §6.1），未完成验证的插件不视为可用。
7. **生成项目目录规则（强制）**：所有「生成/装配出来的上位机项目」一律放在仓库根目录 `projects/{项目名称}/` 下，**绝不写入或注册到 `HmiBuilder.slnx`**（宿主解决方案只含框架工程，不含生成产物）。其中：
   - `{项目名称}` 为**占位符**，指代该生成项目的实际名称（如 `PumpScada`），每个项目独占一个子目录。
   - 每个项目目录内须含 `output/{版本}/` 子目录，用于存放该项目**完成装配并编译后生成的产物**（可执行文件、依赖、配置等）；`{版本}` 为**占位符**，指代该次产出的版本号（如 `1.0.0`）。
   - 生成逻辑统一用 `Hmi.Abstractions.Assembly.ProjectPaths` 计算路径，不得硬编码其他位置。`projects/**/output/`、`projects/**/bin/`、`projects/**/obj/` 已 gitignore（产物不入库），但客户定制插件源码（`projects/{项目名称}/plugins/`）入库。
8. **宿主骨架与 agent 分离（强制）**：宿主骨架工程**独立维护**在 `templates/host-skeleton/`（在 `HmiBuilder.slnx` 的 `/templates/` 解决方案文件夹下纳入管理，用于统一还原与编译校验，但不属于客户生成产物），作为客户项目的可复制模板。规则：
   - 每接一个客户项目，用 `Hmi.Abstractions.Assembly.ProjectPackager` 从 `templates/host-skeleton/` 复制一份到 `projects/{项目名称}/`，在该目录集成插件并 `dotnet publish` 打包 exe。
   - 运行时契约与装配能力（`Contracts/Bus/Plugins/Assembly/Templates`）由 **`Hmi.Abstractions` NuGet 包**提供，宿主模板通过 `PackageReference` 引用（复制后 `dotnet restore` 从私有源拉取），**不得内嵌契约文件**（避免类型重复）。
   - 客户项目之间**互不干扰**（各自独立复制到独立目录）；打包过程**绝不修改** `templates/host-skeleton/` 里的原始骨架；模板目录不得残留 `bin/`、`obj/` 等构建产物。
9. **插件归属（强制）**：插件分两类，按「是否可跨客户复用」归类，**与插件 ID/命名是否含 `hmi` 前缀无关**（`hmi.*` 仅是统一标识命名空间，不代表 HMI 专属）：
   - **通用能力插件（可跨客户复用）**：统一放在 `src/plugins/{插件}/`（源码入库），作为 agent 项目的通用能力沉淀。协议驱动（Modbus TCP）、报警引擎、趋势图等 SCADA 通用能力均属此类，即便其 ID 为 `hmi.driver.modbus-tcp` / `hmi.logic.alarm-engine` / `hmi.ui.trend-chart`。
   - **客户定制插件（仅该客户专用）**：放在 `projects/{项目名称}/plugins/`（源码入库），不入 `src/`。
   - 两类插件的 `ProjectReference` 指向 `Hmi.Abstractions` 时须用正确的相对路径（`src/plugins/{插件}/` 到 `src/` 为 2 级 `..`；`projects/{项目名称}/plugins/{插件}/` 到仓库根为 4 级 `..`）。
10. **技能（skill）统一目录（强制）**：后续所有「新增技能」一律放在 `src/HmiBuilder/skills/` 下，每个技能一个子目录（技能名 kebab-case），并以 `SKILL.md` 为入口。定位与既有概念严格区分，不得混放：
   - `src/HmiBuilder/skills/` —— 应用内「技能定义包」（描述 + 参数 schema + 脚本/配置，非编译型 UI 源）；
   - `src/HmiBuilder.Core/Skills/` —— 统一 C# 技能管理代码（`SkillCatalog`/`SkillDiscoverer` + 上位机 Agent 领域 skill `IDomainSkill`/`ScadaSkill`，决策 D8）；
   - `src/plugins/` —— 通用能力「插件」工程（`Hmi.Plugin.*` 五件套）。
   - 技能目录不得包含 UI 编译源（`.axaml`/`.cs`）；需 C# 领域能力时应复用 `HmiBuilder.Core.Skills` 与 `Hmi.Abstractions` 既有契约。详细约定见 `src/HmiBuilder/skills/README.md`。

---

## 5. 开发流程

1. **先分析现有代码**：动任何文件前，先读相关现有实现与文档，保持一致。
2. **编号需求**：涉及通用上位机 Agent 的新需求，先对齐 `ARCHITECTURE-HMI-AGENT.md` 的决策编号（D1–D25）与 `ROADMAP-HMI-AGENT.md` 的阶段。
3. **避免破坏性变更**：新增优先于修改；修改已有契约/接口前评估对现有测试的影响。
4. **保持单测通过**：任何改动后跑 `dotnet build` + `dotnet test`，不得引入回归。

---

## 6. 测试与验证要求

**命令**（在仓库根执行）：

```bash
dotnet restore HmiBuilder.slnx
dotnet build HmiBuilder.slnx -c Release        # 期望：0 警告 0 错误
dotnet test HmiBuilder.slnx -c Release         # 期望：全绿
# 回退（若 VSTest 适配器异常）：
dotnet run --project tests/HmiBuilder.Tests -c Release
```

**要求**：

- 新增公开契约/逻辑必须有对应单测（命名 `<被测对象>Tests.cs`，放 `tests/HmiBuilder.Tests/Core/` 或对应目录）。
- 静态守卫测试（`tests/HmiBuilder.Tests/Static/ArchitectureGuardTests.cs`）是合规闸门，改动必须让它们通过。
- 测试用 `xunit.v3`（`[Fact]` / `[Theory]`），时间相关用 `FakeTimeProvider`（`Microsoft.Extensions.TimeProvider.Testing`）。
- 已知既有问题（不影响本次改动时，如实上报，不擅自扩大改动范围）：详见 §8。

### 6.0 生成项目 exe 的 GUI 实际启动验证（强制）

> 凡是「生成/装配出的上位机项目」（`projects/{项目名称}/`），构建产出 exe 后，**必须做 GUI 实际启动验证**才算交付完成。仅凭「PE 头有效 + 依赖 dll 齐全 + 构建 0 错误」不足以宣称可运行——那只证明「编译产物合法」，不证明「运行时能进入 GUI 事件循环」。

**验证步骤（缺一不可）：**

1. **进程存活验证**：启动 exe，在观察窗口（建议 ≥ 6 秒）内进程须持续存活（`poll() is None`），证明已创建窗口并进入消息循环，而非启动即崩溃。
   ```bash
   python src/HmiBuilder/skills/scadaskill/scripts/verify_gui_launch.py \
     --exe "projects/{项目名称}/output/{版本}/HmiBuilder.Host.exe" --wait-seconds 8
   ```
   - 判定：`success=true` / `reason=gui_event_loop_alive`。
   - 脚本自带超时与进程清理（terminate/kill），**不得留下孤儿进程**。
2. **主窗口验证**（GUI 平台）：确认主窗口标题非空，证明窗口真实创建（不只是后台进程存活）。Windows 用 PowerShell：
   ```powershell
   $p = Start-Process -FilePath "<exe>" -WorkingDirectory "<exe目录>" -PassThru
   Start-Sleep -Seconds 6; $p.Refresh()
   $p.MainWindowTitle   # 非空即通过
   if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force }
   ```
3. **清理**：验证结束必须终止测试进程，不留后台驻留。

**回报要求**：报告 exe 绝对路径、字节数、进程存活观察时长、主窗口标题。任一项不通过则回退修复，不得声称「可运行」。

**例外**：无 GUI 的控制台装配工程（如 `HmiBuilder.Core` 单测）不适用本节；仅针对 `OutputType=WinExe` 的生成上位机项目。

---

## 6.1 插件打包 / 发布 / 拉包验证（每个插件强制）

> 每个通用能力插件（`src/plugins/Hmi.Plugin.*`）在「新增或改动」后，都必须完成下面的**完整验证闭环**，缺一不可。这是插件进入可用状态的前提，不是可选步骤。

**验证闭环三步骤：**

1. **打包**：把插件工程打成 `.nupkg` 包。
   ```bash
   dotnet pack src/plugins/Hmi.Plugin.<Name>/Hmi.Plugin.<Name>.csproj -c Release -o artifacts/
   ```
   - 包名（PackageId）统一用 manifest 的 `id`（如 `hmi.driver.modbus-tcp`），与 `IPluginBootstrapper.PluginId` 三者一致，保证「查包 → 下载 → 读 manifest → 装配」闭环无歧义。
   - 必须确认 `.nupkg` 内包含五件套：代码（`lib/*/<AssemblyName>.dll`）+ `manifest.json`（内嵌或作为 content）+ README + 默认配置 + 契约声明。

2. **发布到私有源**：用 API Key 推送 `.nupkg` 到私有源（`http://localhost:5000/v3/index.json`）。
   ```bash
   dotnet nuget push artifacts/<PackageId>.<Version>.nupkg \
     --api-key <key> --source http://localhost:5000/v3/index.json
   ```
   - `<PackageId>` 即 manifest 的 `id`（如 `hmi.driver.modbus-tcp`），`<Version>` 为版本号。
   - **API Key 不得写进命令历史/源码/仓库**；从 `nuget.sources.json`（已 gitignore）或环境变量读取。
   - 发布后确认私有源能查询到该包（`/v3/search?q=<id>` 返回结果）。

3. **真实拉包**：用 `NuGetPluginResolver` 从私有源真实拉取该包并装配，验证「源 → 落地 plugins 目录 → 提取 manifest → 装配」闭环。
   - 走 `NuGetSourceConfigLoader.Load()` 读取私有源配置（含凭据）。
   - 拉取成功后，`ResolvedPlugin.Manifest.Id` 与插件 ID 一致，`.nupkg` 落地目标目录。

**验证产物与回报：**

- 报告 `.nupkg` 的绝对路径、字节数、包内文件清单。
- 报告私有源查询结果（是否可见该包及版本）。
- 报告真实拉包是否成功、落地路径、manifest 校验结果。
- 三步骤全部成功，该插件才算「已发布可用」；任一失败则回退修复，不视为完成。

---

## 7. 提交与协作规则

- **阶段完成即提交推送（强制）**：每完成一个实施阶段（见 `docs/ROADMAP-HMI-AGENT.md` 的阶段划分，或任务列表中每个独立阶段），**立即**将本阶段所有变更 `git commit` 并 `git push` 到当前分支。提交信息须明确标注对应阶段（如 `阶段0：HMI 地基契约 + 事件总线`）。**只有 commit + push 都成功，该阶段才算完成**；禁止攒到全部阶段结束后再统一提交/推送。
- **小步提交**：阶段内一个逻辑变更一个 commit，提交信息说明「做了什么 + 为什么」。
- **不提交**：`bin/ obj/ .vs/ *.user logs/ secrets.json artifacts/`（已在 `.gitignore`）。
- **不改动自动生成物**：`obj/`、`bin/`、`TestResults/` 不纳入版本。
- **文档同步**：功能改动若影响架构/契约，同步更新对应 `docs/` 文档；新增决策记录到 `ARCHITECTURE-HMI-AGENT.md` 决策表。
- **回报验证结果**：完成任务后，报告 `dotnet build` / `dotnet test` 的实际结果（含通过/失败数），而非口头声称「已通过」。

---

## 8. 已知既有问题（记录在案，勿重复排查）

| # | 现象 | 根因 | 状态 |
|---|------|------|------|
| 1 | `MarkdownParserTests` 的 2 个用例（`Parse_FencedCode_KeepsLanguageAndLines`、`Parse_UnclosedFence_StillProducesCodeBlock_WithoutThrowing`）在 Windows 本地失败 | `git config core.autocrlf=true` 把测试源码里的 `\n` 字面量 checkout 成 `\r\n`，而断言期望 `\n`（`.editorconfig` 要求 `eol=lf`，但被 autocrlf 覆盖） | 待修复：建议加 `.gitattributes`（`*.cs text eol=lf`）并重设换行符；属破坏性变更，需主理人确认后实施 |
| 2 | `ArchitectureGuardTests.FindRepoRoot` 原只认 `HmiBuilder.sln` | 仓库已迁至 `.slnx` | 已修复（现兼容 `.sln` / `.slnx`） |

> 修复问题 1 前，`dotnet test` 会报 2 个失败；这两个失败与「通用上位机 Agent 地基」改动无关，属仓库换行符环境问题。
