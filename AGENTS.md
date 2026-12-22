# AGENTS.md —— 项目协作规范

本文件是 AI 协作代理（以及任何新加入的工程师）在本仓库工作时的**长期规范**。规则与现有实现和文档保持一致；若与某份 `docs/` 文档冲突，以更具体的文档为准，并回报主理人。

---

## 1. 项目定位与适用范围

本仓库包含两条主线，**共享同一套 `DshUiClone.Core` 契约层与 Avalonia 前端**：

1. **DeepSeek Harness UI 复刻**（已交付）：一个 `.NET 10 / Avalonia 12 / C# / MVVM` 的本地 AI 对话客户端，复刻 DeepSeek Harness 界面。文档见 `docs/PRD.md`、`docs/ARCHITECTURE.md`、`docs/IMPLEMENTATION.md`、`docs/QA-REPORT.md`。
2. **通用上位机 Agent**（进行中）：在聊天前端之上，演进为「根据需求选插件、自动装配、生成可编译上位机应用」的生成器。文档见 `docs/ARCHITECTURE-HMI-AGENT.md`、`docs/ROADMAP-HMI-AGENT.md`，已落地代码在 `src/DshUiClone.Core/Hmi/`。

**适用范围**：本规范适用于 `src/`、`tests/`、`docs/` 下的全部改动。改造/新增功能时，两条主线的约束都要遵守。

---

## 2. 目录与文件约定

```
DshUiClone.slnx                  # 解决方案（.slnx 格式）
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
  DshUiClone.Core/               # 契约层（零 UI 依赖）
    Abstractions/ Models/ Events/ Errors/ Mock/ DeepSeek/ Hmi/
  DshUiClone/                    # Avalonia 应用（Views/ViewModels/Services/Styles/Controls/Markdown）
tests/
  DshUiClone.Tests/              # xunit.v3 测试（Core/ Headless/ Static/ Support/）
```

**依赖方向（禁止反向）**：`DshUiClone → DshUiClone.Core`；`DshUiClone.Tests → 两者`；`DshUiClone.Core → 无（仅 BCL + Agent Framework 包）`。

**Hmi 子命名空间**（通用上位机 Agent 地基，`DshUiClone.Core.Hmi.*`）：
- `Hmi.Contracts` — 核心数据契约（强类型 interface + 枚举）
- `Hmi.Bus` — 事件总线 + topic 约定
- `Hmi.Plugins` — 插件五件套接口

---

## 3. 代码风格

遵守 `.editorconfig`（已配置）：4 空格缩进、`charset=utf-8`、`end_of_line=lf`、`insert_final_newline=true`、文件作用域命名空间（`file_scoped`）、Allman 大括号（`csharp_new_line_before_open_brace = all`）、一律大括号（`csharp_prefer_braces`）。

补充约定：

- **命名空间**：文件作用域命名空间；Core 用 `DshUiClone.Core.*`，App 用 `DshUiClone.*`，测试用 `DshUiClone.Tests.*`。
- **record 优先**：DTO 用 `sealed record`；需要可选/默认值用位置参数默认值（如 `SettingsPatch`）。
- **契约用 interface，实现用 sealed class**：`IHmiData` 等契约接口；`InMemoryEventBus`、`PluginManifest` 等实现 `sealed`。
- **中文 XML 文档注释**：公开契约/接口/枚举必须有中文 `///` 说明（含边界语义，如「ct 必须被尊重」）。
- **零裸色值**：`src/DshUiClone` 除 `Styles/Tokens.axaml`（唯一颜色定义处）与 `Styles/Metrics.axaml`（阴影字符串）外，任何 `.axaml`/`.cs` 不得出现 `#RRGGBB` / `rgb()` / `new SolidColorBrush(...)`；一律 `{DynamicResource dsw-…}`。
- **CPM**：`PackageReference` 不写 `Version`；新包必须先在 `Directory.Packages.props` 声明。
- **字符串**：仅用 ASCII 直引号 `"` `'` 作代码语法；自然语言（注释、文案）用中文全角标点。

---

## 4. 架构硬约束（不可违反）

1. **Core 零 UI 依赖**：`DshUiClone.Core` 不引用 Avalonia、不引用 App 工程。
2. **UI 只依赖契约**：View/VM 只依赖 `IHarnessBackend` + DTO + 事件 record；`ScriptedHarnessBackend` 只在 `Bootstrapper.cs` 组合根出现一次。
3. **契约真源是 PRD**：`docs/PRD.md` §5 为契约真源；`ARCHITECTURE.md` §3 是落地副本，冲突以 PRD 为准并回报。
4. **编译绑定**：Avalonia 编译绑定默认开启，每个 `.axaml` 必须声明 `x:DataType`（`Styles/*.axaml` 资源文件豁免）。
5. **通用上位机 Agent 的铁律**（来自 `ARCHITECTURE-HMI-AGENT.md`）：
   - LLM 只做「理解 + 提问 + 填 schema」，**不生成业务逻辑代码**；
   - 装配代码零逻辑（声明式 `AddPlugin<...>`）；
   - 插件 = NuGet 包 = 五件套（代码 + manifest + README + 默认配置 + 契约声明）；
   - V1 只做 SCADA 类，视觉放二期（独立 DAG 引擎）。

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
dotnet restore DshUiClone.slnx
dotnet build DshUiClone.slnx -c Release        # 期望：0 警告 0 错误
dotnet test DshUiClone.slnx -c Release         # 期望：全绿
# 回退（若 VSTest 适配器异常）：
dotnet run --project tests/DshUiClone.Tests -c Release
```

**要求**：

- 新增公开契约/逻辑必须有对应单测（命名 `<被测对象>Tests.cs`，放 `tests/DshUiClone.Tests/Core/` 或对应目录）。
- 静态守卫测试（`tests/DshUiClone.Tests/Static/ArchitectureGuardTests.cs`）是合规闸门，改动必须让它们通过。
- 测试用 `xunit.v3`（`[Fact]` / `[Theory]`），时间相关用 `FakeTimeProvider`（`Microsoft.Extensions.TimeProvider.Testing`）。
- 已知既有问题（不影响本次改动时，如实上报，不擅自扩大改动范围）：详见 §8。

---

## 7. 提交与协作规则

- **阶段完成即提交推送（强制）**：每完成一个实施阶段（见 `docs/ROADMAP-HMI-AGENT.md` 的阶段划分，或任务列表中每个独立阶段），**立即**将本阶段所有变更 `git commit` 并 `git push` 到当前分支。提交信息须明确标注对应阶段（如 `阶段0：HMI 地基契约 + 事件总线`）。**只有 commit + push 都成功，该阶段才算完成**；禁止攒到全部阶段结束后再统一提交/推送。
- **小步提交**：阶段内一个逻辑变更一个 commit，提交信息说明「做了什么 + 为什么」。
- **不提交**：`bin/ obj/ .vs/ *.user logs/ secrets.json`（已在 `.gitignore`）。
- **不改动自动生成物**：`obj/`、`bin/`、`TestResults/` 不纳入版本。
- **文档同步**：功能改动若影响架构/契约，同步更新对应 `docs/` 文档；新增决策记录到 `ARCHITECTURE-HMI-AGENT.md` 决策表。
- **回报验证结果**：完成任务后，报告 `dotnet build` / `dotnet test` 的实际结果（含通过/失败数），而非口头声称「已通过」。

---

## 8. 已知既有问题（记录在案，勿重复排查）

| # | 现象 | 根因 | 状态 |
|---|------|------|------|
| 1 | `MarkdownParserTests` 的 2 个用例（`Parse_FencedCode_KeepsLanguageAndLines`、`Parse_UnclosedFence_StillProducesCodeBlock_WithoutThrowing`）在 Windows 本地失败 | `git config core.autocrlf=true` 把测试源码里的 `\n` 字面量 checkout 成 `\r\n`，而断言期望 `\n`（`.editorconfig` 要求 `eol=lf`，但被 autocrlf 覆盖） | 待修复：建议加 `.gitattributes`（`*.cs text eol=lf`）并重设换行符；属破坏性变更，需主理人确认后实施 |
| 2 | `ArchitectureGuardTests.FindRepoRoot` 原只认 `DshUiClone.sln` | 仓库已迁至 `.slnx` | 已修复（现兼容 `.sln` / `.slnx`） |

> 修复问题 1 前，`dotnet test` 会报 2 个失败；这两个失败与「通用上位机 Agent 地基」改动无关，属仓库换行符环境问题。
