# DeepSeek Harness UI 复刻版（Avalonia 本地桌面客户端）

`HmiBuilder` 是一个 **.NET 10 / Avalonia 12 / C# / MVVM** 的跨平台本地桌面客户端，复刻 DeepSeek Harness 0.3.0-rc.4 的界面外观与关键视觉状态。单进程、单窗口、无 WebView、无本地端口；默认通过 **Microsoft Agent Framework**（`Microsoft.Agents.AI.OpenAI`）真实调用 DeepSeek API 进行多轮流式对话；会话数据仅存内存，外观设置落本地 `settings.json`。

## 文档索引

全部设计与过程文档位于 `docs/`，并已作为解决方案文件夹纳入 `HmiBuilder.sln`（在 IDE 解决方案资源管理器中可直接访问）：

| 文档 | 说明 |
| --- | --- |
| [`docs/PRD.md`](docs/PRD.md) | 产品需求规格（UI 外观、契约、验收标准） |
| [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | 系统架构设计（决策 F01–F91、模块划分、关键流程） |
| [`docs/IMPLEMENTATION.md`](docs/IMPLEMENTATION.md) | 实现说明与自验记录（T01–T05） |
| [`docs/QA-REPORT.md`](docs/QA-REPORT.md) | QA 验证报告 |
| [`docs/参考规范-ddd-wpf-hmi.md`](docs/参考规范-ddd-wpf-hmi.md) | 参考仓库 `ddd-wpf-hmi` 工程管理规范证据提取 |
| [`docs/ARCHITECTURE-HMI-AGENT.md`](docs/ARCHITECTURE-HMI-AGENT.md) | 通用上位机 Agent 系统架构设计（决策 D1–D25） |
| [`docs/ROADMAP-HMI-AGENT.md`](docs/ROADMAP-HMI-AGENT.md) | 通用上位机 Agent 分期施工计划（阶段 0–5） |
| [`class-diagram.mermaid`](docs/class-diagram.mermaid) | 类图（Core 契约/实现 + App VM/服务） |
| [`docs/sequence-diagram.mermaid`](docs/sequence-diagram.mermaid) | 时序图（C1–C6） |
| [`docs/archive/ARCHITECTURE-web-superseded.md`](docs/archive/ARCHITECTURE-web-superseded.md) | 旧 Web 版架构（已归档，仅存档，勿照其实现） |

## 工程结构

```
HmiBuilder.sln
├─ Directory.Build.props / Directory.Packages.props / nuget.config / .editorconfig
├─ src/Hmi.Abstractions     # 上位机 Agent 契约与装配层：Contracts / Bus / Plugins / Assembly / Templates，零 UI 依赖
├─ src/HmiBuilder.Core      # Harness 核心：IHarnessBackend / DTO / 11 类事件 / HarnessException；DeepSeekHarnessBackend（MAF 真实调用） + ScriptedHarnessBackend（测试桩）+ Skills，零 UI 依赖
├─ src/HmiBuilder           # Avalonia 应用：Views / ViewModels / Services / Styles / Controls / Markdown
├─ tests/HmiBuilder.Tests   # xunit.v3 3.2.2：Core 单测 + Avalonia.Headless 冒烟
└─ docs/                    # PRD / ARCHITECTURE / IMPLEMENTATION / QA-REPORT / 参考规范 / 类图+时序图 / archive/（旧版归档）
```

依赖方向：`HmiBuilder → Hmi.Abstractions + HmiBuilder.Core`；`HmiBuilder.Tests → 全部`；`HmiBuilder.Core → Hmi.Abstractions`；`Hmi.Abstractions` 不引用任何 UI 包，仅引入 `NuGet.Protocol` / `NuGet.Packaging`（装配引擎用），`HmiBuilder.Core` 仅引入 Microsoft Agent Framework 相关 NuGet 包（`Microsoft.Agents.AI` / `Microsoft.Agents.AI.OpenAI`）。

## 快速开始

```bash
dotnet restore HmiBuilder.sln
dotnet build HmiBuilder.sln -c Release       # 期望：0 警告 0 错误
dotnet run --project src/HmiBuilder          # 打开原生窗口（1440×900，最小 960×640）
dotnet test HmiBuilder.sln                   # 全部用例全绿（含 DeepSeek 后端本地 HTTP 桩测试）
# 若某些环境 VSTest 适配器异常，可回退（xunit.v3 自带 console runner）：
dotnet run --project tests/HmiBuilder.Tests -c Release
```

发布（按目标平台）：

```bash
dotnet publish src/HmiBuilder -c Release -r osx-arm64 --self-contained false
dotnet publish src/HmiBuilder -c Release -r win-x64   --self-contained false
dotnet publish src/HmiBuilder -c Release -r linux-x64 --self-contained false
```

## 数据说明

- 默认后端为 `DeepSeekHarnessBackend`（真实 DeepSeek API：多轮上下文、流式回复、错误处理）；`ScriptedHarnessBackend` 仅保留给单测/离线视觉验收（`Bootstrapper.Build(options: ...)` 时启用）。
- 会话、消息、当前轮次均在**进程内存**中：重启应用后会话清空，回到空态 Hero。
- **外观设置**（主题 / 正文字号 / 模型）写入本地 `settings.json`，重启后恢复：
  - macOS：`~/Library/Application Support/HmiBuilder/settings.json`
  - Windows：`%APPDATA%\HmiBuilder\settings.json`
  - Linux：`~/.config/HmiBuilder/settings.json`
- 脚本化后端（仅测试/离线）：4 种剧本按会话内轮次 `n % 4` 轮转（文本回复 / 思考+回复 / 工具调用 / 需审批），另支持 `/error` 前缀或 `mock-error` 模型触发错误行。

## 真实 DeepSeek 对话（默认后端）

默认后端为 `DeepSeekHarnessBackend`：经 Microsoft Agent Framework（`Microsoft.Agents.AI.OpenAI` 1.22.0 / `Microsoft.Extensions.AI` 10.10.0）流式调用 DeepSeek Chat Completions API。

**API Key 配置（不写入源码/仓库，也不写入 `settings.json`）**，按以下顺序读取：

1. 环境变量 `DEEPSEEK_API_KEY`（优先级最高）
2. 平台用户目录下的 `secrets.json`（JSON 字段 `deepseekApiKey`，建议权限 600；已加入 `.gitignore`）：
   - macOS：`~/Library/Application Support/HmiBuilder/secrets.json`
   - Windows：`%APPDATA%\HmiBuilder\secrets.json`
   - Linux：`~/.config/HmiBuilder/secrets.json`

```json
{ "deepseekApiKey": "sk-..." }
```

- 模型映射：界面模型 `deepseek-v3` → `deepseek-chat`；`deepseek-r1` → `deepseek-reasoner`（推理内容以「思考」折叠行流式展示）。
- 多轮上下文：同一会话内每轮会把此前的 user / assistant 文本消息按顺序作为 `messages` 发给 DeepSeek。
- 错误处理（`error` 事件进入聊天流错误行；无 Key 时在输入卡下方提示）：
  - 未配置 Key：发送前抛 `HarnessException(Internal)`，提示环境变量与 `secrets.json` 路径
  - 鉴权失败（HTTP 401/403）→ `AuthFailed`；限流（429）→ `RateLimited`；5xx → `ServerError`；其他 → `ApiError`
  - 网络异常 → `NetworkError`；超时（默认 120s）→ `Timeout`
  - 点击「停止生成」：取消进行中的请求，轮次以 `stopped` 结束并保留已生成文本

## 手动验收清单 · 脚本化后端（离线/测试用）

> 默认运行已切到真实 DeepSeek 后端；以下 10 步针对测试用 `ScriptedHarnessBackend`（`Bootstrapper.Build(options: new ScriptedBackendOptions())`，单测与 Headless 视觉验收使用）。



1. `dotnet run --project src/HmiBuilder`：首屏出现 1440×900 浅色窗口，左侧 280px 侧栏（品牌字标 + 新建会话 + 工作区 + 无会话 + 设置），主区为 Hero（鲸鱼 +「探索未至之境」+ 预览版徽标 + 工作区行 + 圆角 28 输入卡）。
2. 输入文本后 `Enter` 发送（`Shift+Enter` 换行）：右侧出现用户气泡，助手正文逐字流出，尾部显示 0.5px 分隔线 +「深度求索中，用时 0:xx ···」shimmer 运行态；发送键切为「停止」。
3. 第 2 次发送：出现「思考」折叠行（点击展开/收起）；第 3 次发送：出现工具行 `读取文件`（运行中旋转 → 完成变绿，可展开查看输出）。
4. 第 4 次发送：出现审批卡片（橙色 1px 边 + 橙色提示条 + 命令预览 + 「拒绝 (Ns)」与「允许」）；点「允许」→ 卡片禁用、提示条转中性、显示「已允许」，正文继续并结束；再次执行第 4 轮点「拒绝」→ 工具行变红、正文「已跳过该命令」。
5. 发送 `/error 测试`（或设置页选择 `mock-error` 模型后发送）：出现错误行（红点 + 红色标题「请求出错」+ 灰色说明 + 右侧错误码 `TurnError`）；运行态消失。
6. 重新发送一条长回复并在运行中点「停止」：运行态消失，助手尾部出现「已中断」标记，已生成文本保留。
7. 侧栏点「新建会话」或按 `Ctrl/⌘+N`：列表新增「新会话」并选中；点击行切换会话（hover 与选中同底）；行右侧「×」删除；窗口标题随会话标题变为 `新会话 — DeepSeek Harness`。
8. 把窗口拉窄到 < 1024：侧栏自动收为 56px 图标轨（新建 / 会话图标 / 设置）；再缩到 < 768：侧栏变为抽屉（左上按钮打开，遮罩 24% 黑，点遮罩关闭）。
9. 侧栏点「设置」：进入设置页（`← 返回` + 外观卡 + 通用卡）。切换「深色」：整窗即时换肤（侧栏/气泡/输入卡/代码块/审批条同步）；拖动「正文字号」滑杆 10–22：正文与次级字号联动；切换模型；关闭应用再打开：主题/字号/模型恢复，会话为空（Hero）。
10. 悬停/键盘 Tab 焦点：行 hover 交互底、焦点 2px 蓝色环；模型 chip 打开半透明菜单（圆角 16 + prominent 阴影，右侧下拉），选择后 chip 文案更新并写入 `settings.json`。

## 已知差异（来自 ARCHITECTURE §8.1 / §6）

- 菜单表面无 `backdrop-filter` 模糊：Avalonia 12 已移除 `BlurEffect` 类，采用半透明底（`#B3FCFDFE` / 深 `#B32C2C2E`）+ `elevation-prominent` 阴影近似（Δ9）。
- 不支持 `corner-shape: superellipse(1.5)`：统一普通圆角，正圆按钮用 `CornerRadius = 宽/2`。
- `tabular-nums` 用等宽字体族近似（`TextBlock.tabular` → 代码字体栈）。
- Avalonia 12 无 `Grid/StackPanel.Padding`：等价内距由包裹 `Border` 实现（视觉一致）。
- 滚动条皮肤使用自定义 `ControlTheme` 覆盖 Fluent（5px、thumb 圆角 2.5、`scrollbar-bg-l1/hover-l1`）。
- P2 项（右侧栏、计划卡、Todo、ContextMeter、Toast、会话搜索、附件面板）不在实现范围。
