# PRD：DeepSeek Harness（DSH）UI 外观复刻版（Avalonia 本地桌面客户端）

- Language: 中文
- Programming Language: **C# / .NET 10**
- UI 技术栈：**Avalonia 12**（本地缓存版本 12.0.4 / 12.1.1）、**CommunityToolkit.Mvvm 8.4.2**（MVVM 源生成器）；测试基线 **xunit 2.9.x + Avalonia.Headless.XUnit 12.0.4**
- Project Name: `HmiBuilder`（解决方案 `HmiBuilder.sln`；工程：`src/HmiBuilder`（Avalonia 应用）、`src/HmiBuilder.Core`（契约 + DTO + 事件 + 进程内 mock 服务，零 UI 依赖）、`tests/HmiBuilder.Tests`）
- 交付形态：**跨平台本地桌面客户端**（Windows / macOS / Linux），原生 Avalonia 控件渲染；**非 Web 形态**：不嵌入 WebView，不依赖任何网页运行时，不监听本地端口，不发起任何网络请求
- 版本基线：目标应用 DeepSeek Harness 0.3.0-rc.4（Electron/Web 同源 UI）
- 事实来源：官方 MIT 源码 `/tmp/_dsh_src`（布局 `ui-layout`、token `ui-theme`、聊天 `ui-chat`/`ui-conversation`、侧边栏 `ui-sidebar`/`ui-workspace`、面板 `ui-approval`/`ui-plan`/`ui-tool` 等）。本文 §4 所有色值/尺寸/文案均从源码 CSS 变量、样式表与 locale 字典提取（**源码事实，技术栈更换不改动**），§5 起为 Avalonia 落地与契约。

---

## 1. 原始需求复述与产品定位

用户要求按**方案 (d)** 实现，并明确技术路线为 **Avalonia 本地客户端**（原话："我是让你用 Avalonia 做一个本地客户端复刻 DeepSeek harness"）：

1. **只复刻 UI 外观**：布局、配色、字体、间距、组件样式、关键视觉状态尽量与 DeepSeek Harness 一致，以**界面相似度优先**；
2. **后端不照搬原系统**：在进程内自建**最小可用逻辑**（内存数据 + 确定性脚本化流式输出），只为让页面"能跑、能点、能看到状态变化"；不接真模型、不落真实网络请求；
3. **前后端连接点清晰**：以一个明确的服务契约（`IHarnessBackend`）划分 UI 与逻辑，接口、DTO、事件类型、错误码成文，UI 只依赖接口与 DTO，可在换实现（真实后端 / 另一套 mock）时零改动 UI；
4. **Avalonia 本地桌面**：单进程、无端口、无代理，`dotnet run` 直接出窗口。

### 1.1 产品目标（3 个正交目标）

| # | 目标 | 判定方式 |
|---|------|----------|
| G1 | 首屏视觉与目标一致：三栏 AppFrame + 侧边栏 + 聊天列 + 输入卡片 | 1440×900 窗口下逐区域比对色值/尺寸/字体，偏差可列举 |
| G2 | 关键视觉状态可视：空态 Hero / 流式输出 / 工具调用行 / 审批卡片 / 错误行 | 通过脚本化进程内服务能触发全部状态并被 UI 正确呈现 |
| G3 | 基础交互闭环可用：建会话、发消息、收流、审批、停止、切主题/字号、切会话 | 原生窗口内走通全链路；关掉再开，内存数据按假设重置（见 §7） |

### 1.2 范围边界

**做（In scope）**：原生桌面窗口（可缩放、最小尺寸 960×640、标题随会话变化）、AppFrame 三栏骨架与响应式、左侧边栏（品牌/新建会话/工作区与会话列表/设置入口）、主聊天区（标题栏、会话流、输入卡片、流式状态）、欢迎 Hero、审批卡片、工具行、设置页（外观/通用）、模型选择、浅/深色主题、进程内 `IHarnessBackend` 实现。

**不做（Out of scope）**：真实 Agent 能力与真实模型调用、macOS 原生窗口毛玻璃（vibrancy）与系统标题栏深度定制、插件市场、终端/文件预览/右侧栏面板、多 Agent、语音、账号体系、计费、Web 部署。

---

## 2. 用户故事

| # | 场景 |
|---|------|
| US-1 | 作为**新用户**，我双击本地客户端，立刻看到一个干净的欢迎页和输入框，以便直接开始对话。 |
| US-2 | 作为**使用者**，我在输入框里打字发送后，希望看到我的气泡右对齐、助手回复逐字流出，并看到"深度求索中，用时 0:07 ···"的运行状态。 |
| US-3 | 作为**使用者**，当助手要执行命令时，我希望看到审批卡片与醒目的橙色提示，点击"允许"或"拒绝"后卡片变为已处理。 |
| US-4 | 作为**使用者**，我希望在左侧栏新建/切换/删除会话，并且在拉窄窗口时侧边栏能收成图标轨或抽屉而不遮住聊天。 |
| US-5 | 作为**使用者**，我希望在设置里切换浅色/深色与正文字号，整个窗口的配色与排版随之变化，重启后仍记得。 |

---

## 3. 需求池（按界面相似度优先级）

### P0 — 必须（界面骨架与核心状态）

| ID | 需求 | 说明 |
|----|------|------|
| P0-1 | 三栏 AppFrame 网格 | 左侧边栏 / 主列 / 右侧栏占位；尺寸与折叠规则见 §4.1 |
| P0-2 | 侧边栏 | 品牌 Wordmark、新建会话按钮、分组行、会话行、设置入口；展开 280px / 收起 56px 图标轨 |
| P0-3 | 主区标题栏 | 高 40/76px，底部分隔线 0.5px border-l3，标题 14/20 截断 |
| P0-4 | 空态 Hero | 居中竖直栈：26/32 wt500 标题（鲸鱼 + 文案）→ 工作区切换行 → 输入卡片，间距 12px |
| P0-5 | 输入卡片 | 28px 圆角、软阴影、上行输入区 + 下行工具行（+ / 模式 / 模型 / 发送） |
| P0-6 | 会话流渲染 | 用户气泡右对齐；助手正文全宽左对齐；块间距规则见 §4.4 |
| P0-7 | 流式状态 | "深度求索中，用时 m:ss ···" 蓝色 shimmer + 鲸尾图标 + 顶部 0.5px 分隔线 |
| P0-8 | 工具调用行（折叠） | 24px 高、16px 图标位 + 13px 标题，tertiary 色，hover 升至 secondary |
| P0-9 | 审批卡片 | 1px 警告色边框 + 橙色提示条 + 标题 + 底部双按钮（允许/拒绝） |
| P0-10 | 错误行 | 红点 + 红色标题 13/20 wt600 + 灰色说明 |
| P0-11 | 菜单/浮层表面 | 半透明菜单（70% 底 + 背景模糊近似）+ prominent 阴影 |
| P0-12 | **进程内最小逻辑服务** | `IHarnessBackend`：会话 CRUD + 发消息 + 事件流（`IAsyncEnumerable<BackendEvent>`）+ 审批 + 停止 + 设置读写；内存存储、无 IO |

### P1 — 应当（保真度提升）

| ID | 需求 | 说明 |
|----|------|------|
| P1-1 | 深色主题全量 token | 等价 `body[data-ds-dark-theme]` 的全量换肤（Avalonia `RequestedThemeVariant`/`ThemeVariant`），含侧边栏/气泡/代码块/审批条 |
| P1-2 | 字号偏好 | 正文 10–22px（默认 14），次级字号按 `setting-1 / setting-2` 规则联动 |
| P1-3 | 模型选择器 | 28px 高 chip，13/20，最多 360px，hover 底色，菜单右侧下拉 |
| P1-4 | 设置页（外观/通用） | 侧栏入口打开主区设置视图：分组卡片 + 行条目，返回聊天 |
| P1-5 | 响应式三档 | 窗口宽 ≥1024 展开；<1024 自动收轨；<768 抽屉覆盖 + 24% 黑遮罩 |
| P1-6 | 思考/推理折叠块 | "思考"折叠行，展开后正文降调显示 |
| P1-7 | 消息操作行 | 复制/重试等 28px 图标按钮行，最新消息常显、历史 hover 才显 |
| P1-8 | 滚动条皮肤 | 5px 宽、thumb = scrollbar-bg-l1/l2，hover 对应 token（覆写 ScrollBar 模板） |
| P1-9 | 快捷键提示 | 新建会话按钮 hover 时在右侧淡入 `⌘N` 提示并做右侧渐隐遮罩 |
| P1-10 | 窗口标题联动 | 标题栏文案随当前会话标题/产品名更新（对应源 `DocumentTitle`） |

### P2 — 可选（占位即可）

| ID | 需求 |
|----|------|
| P2-1 | 右侧栏面板（文件/终端/网页预览）占位：默认 0 宽，展开按 45%（min 300 / max 70% 窗口） |
| P2-2 | 计划模式卡片、Todo 面板、上下文用量环（ContextMeter） |
| P2-3 | Toast 提示（底 = toast-bg，白字） |
| P2-4 | 会话搜索（侧栏内联搜索胶囊） |
| P2-5 | 语音、Office 预览、插件市场、CUA —— 不做 |

---

## 4. UI 外观规格（源码提取 · 技术栈无关事实）

> 本节的 token 名（`--dsw-*` / `--dsh-*`）、色值、像素、字号、文案全部是**源应用源码事实**，不随实现技术栈变化；Avalonia 落地方式见 §5.7（`ThemeVariant` 双资源字典 + 同名资源键）。

### 4.1 布局：AppFrame 三栏

```
┌──────────────┬────────────────────────────────────┬─────┐
│ 侧边栏 280px  │ 主区（聊天列）                       │ 右栏 │
│ (min 264/    │  标题栏 40px（有 tab 时 76px）        │ 0   │
│  max 420)    │  ┌──────────────────────────────┐  │ 拖拽展开│
│              │  │  会话流 scroll  padding 16   │  │ 45%  │
│ 品牌行 60     │  │   列宽 clamp(680, 64%, 880)  │  │     │
│ 新建会话 38   │  │   用户气泡右对齐 / 助手左对齐  │  │     │
│ 面板行 32     │  └──────────────────────────────┘  │     │
│ 会话行 32     │  输入卡片（content+32 宽，居中）      │     │
│ 设置行 42     │                                      │     │
└──────────────┴────────────────────────────────────┴─────┘
```

| 参数 | 值（源码常量 `columns.ts` / `AppFrame.module.css`） |
|------|------|
| 页面背景 | `--dsw-alias-bg-base` |
| 侧边栏宽 | 默认 280；拖拽区间 264–420；收起轨 56；<1024px 自动收轨；<768px 变抽屉覆盖（`inset:0 auto 0 0`，z-index 71，遮罩 z 70） |
| 侧边栏填充 | `--dsw-specific-sidebar-fill`；右分隔 `0.5px solid var(--dsw-alias-border-l3)` |
| 主列最小宽 | `CENTER_MIN = 400`；列声明 `minmax(400px, 1fr)` |
| 右栏 | 默认无轨道（0）；`RIGHTBAR_MIN 300`、默认比例 45%、最大 70% viewport |
| 拖拽手柄 | 8px 命中条（`margin-left:-4px`），`cursor: col-resize`，z-index 11，无可见 pill |
| 过渡 | 列宽显隐 `grid-template-columns 0.3s cubic-bezier(.4,0,.2,1)`；拖拽中 `transition: none` |
| 遮罩 | `--dsw-alias-bg-mask-1`（浅 `rgba(0,0,0,.24)` / 深 `rgba(0,0,0,.5)`） |

### 4.2 配色 Token（浅 / 深）

主色板取自 `ui-theme/src/styles/design-platform.css`。实现时以同名资源键落到 Avalonia `ResourceDictionary` 的 `ThemeDictionaries[Light]` / `ThemeDictionaries[Dark]`；**禁止在控件里写裸色值**。

**表面与文字**

| Token | 浅色 | 深色 | 用途 |
|-------|------|------|------|
| `--dsw-alias-bg-base` | `#FFFFFF` | `rgb(21,21,23)` | 主区底色 |
| `--dsw-specific-sidebar-fill` | `rgb(249,250,251)` | `rgb(27,27,28)` | 侧栏底 |
| `--dsw-alias-bg-layer-1/2/3` | `#FFFFFF` | `rgb(35,35,36)` / `rgb(44,44,46)` / `rgb(53,54,56)` | 浮层分层 |
| `--dsw-alias-label-primary` | `rgb(15,17,21)` | `rgb(249,250,251)` | 正文 |
| `--dsw-alias-label-secondary` | `rgb(97,102,107)` | `rgb(207,211,214)` | 次级/图标 |
| `--dsw-alias-label-tertiary` | `rgb(129,133,140)` | `rgb(173,178,184)` | 辅助说明 |
| `--dsw-alias-label-caption` | `rgb(173,178,184)` | `rgb(129,133,140)` | 占位符/时间 |
| `--dsw-alias-label-on-color` | `#FFFFFF` | `#FFFFFF` | 蓝底白字 |
| `--dsw-alias-link` | `rgb(65,118,230)` | `rgb(122,170,255)` | 链接 |
| `--dsw-alias-border-l1` | `rgba(0,0,0,.04)` | `rgba(255,255,255,.06)` | 发丝线 |
| `--dsw-alias-border-l2` | `rgba(0,0,0,.10)` | `rgba(255,255,255,.12)` | 输入框描边 |
| `--dsw-alias-border-l3` | `rgba(0,0,0,.12)` | `rgba(255,255,255,.16)` | 分隔线/按钮描边 |
| `--dsw-alias-border-l4` | `rgba(0,0,0,.16)` | `rgba(255,255,255,.20)` | 强描边 |

**交互与状态**

| Token | 浅色 | 深色 | 用途 |
|-------|------|------|------|
| `--dsw-alias-interactive-bg-hover` | `rgba(38,49,72,.06)` | `rgba(255,255,255,.08)` | hover 行/图标 |
| `--dsw-alias-interactive-bg-active` | `rgba(38,49,72,.10)` | `rgba(255,255,255,.14)` | 按下 |
| `--dsw-alias-interactive-bg-hover-solid` | `rgb(241,243,245)` | `rgb(53,54,56)` | 实心 hover 面 |
| `--dsw-alias-button-primary-fill` | `rgb(15,17,21)`（墨色） | `rgb(249,250,251)` | 主按钮 |
| `--dsw-alias-button-primary-hover` | `rgb(67,69,74)` | `rgb(235,238,242)` | 主按钮 hover |
| `--dsw-alias-button-elevated-fill` | `#FFFFFF` | `rgb(67,69,74)` | "新建会话"底 |
| `--dsw-alias-button-floating-hover` | `rgb(241,243,245)` | `rgb(53,54,56)` | 上者 hover |
| `--dsw-alias-button-info-fill` | `rgb(65,118,230)` | `rgb(122,170,255)` | **发送按钮** |
| `--dsw-alias-button-info-hover` | `rgb(122,170,255)` | `rgb(65,118,230)` | 发送 hover |
| `--dsw-alias-state-business-primary` | `rgb(65,118,230)` | `rgb(122,170,255)` | 焦点环/选中强调 |
| `--dsw-alias-state-success-primary` | `rgb(34,197,94)` | 同 | 成功 |
| `--dsw-alias-state-warn-primary/secondary/tertiary` | `rgb(245,158,11)` / `rgb(247,173,49)` / `rgb(254,245,231)` | 同 / 同 / `rgb(39,36,31)` | 审批卡 |
| `--dsw-alias-state-error-primary` | `rgb(236,19,19)` | `rgb(242,90,90)` | 错误 |
| `--dsw-alias-state-done-primary` | `rgb(124,58,237)` | `rgb(167,139,250)` | 完成态紫 |

**聊天专用**

| Token | 浅色 | 深色 | 用途 |
|-------|------|------|------|
| `--dsw-specific-bubble` | `rgb(237,243,254)` | `rgb(44,44,46)` | 用户气泡 |
| `--dsw-specific-input-major` | `#FFFFFF` | `rgb(44,44,46)` | 输入卡片/审批卡底 |
| `--dsw-specific-selector` | `rgb(245,246,247)` | `rgb(53,54,56)` | 圆形工具按钮底 |
| `--dsw-alias-markdown-code-block` | `rgb(249,250,251)` | `rgb(27,27,28)` | 代码块 |
| `--dsw-alias-markdown-code-block-banner` | `rgb(249,250,251)` | `rgb(44,44,46)` | 代码块顶栏 |
| `--dsw-alias-markdown-inline-code` | `rgb(250,250,250)` | `rgb(41,41,41)` | 行内代码 |
| `--dsw-alias-toast-bg` | `rgb(53,54,56)` | `rgb(67,69,74)` | Toast |
| `--dsw-alias-label-deep-diving` | `color-mix(deepseek-500 70%, blue-950)` | 同式（深色 token 另算） | 运行中文字 |
| `--dsw-alias-scrollbar-bg-l1` | `rgb(229,229,229)` | `rgb(60,60,61)` | 滚动条 |

**动效与圆角**（`base.css`）

| 变量 | 值 |
|------|-----|
| `--ds-ease-in-out` | `cubic-bezier(0.4, 0, 0.2, 1)` |
| `--ds-transition-duration(-fast/-slow)` | `0.2s` / `0.1s` / `0.3s` |
| `--dsw-radius-xs/sm/md/lg/xl/panel` | `4px / 8px / 12px / 16px / 20px / 28px` |
| `--dsw-focus-ring-width` | `2px`，颜色 `--dsw-alias-state-business-primary`，`outline-offset: -2px`（密集区） |
| 圆角曲率 | 支持时 `corner-shape: superellipse(1.5)`；正圆（`999px/50%`）需显式 `corner-shape: round`（Avalonia 不支持曲率控制：统一普通圆角，正圆用 `CornerRadius = 宽/2`） |

### 4.3 字体排版

| 项 | 值 |
|----|-----|
| 正文字体栈 | `-apple-system, BlinkMacSystemFont, 'Segoe UI', 'PingFang SC', 'Hiragino Sans GB', 'Microsoft YaHei', 'Helvetica Neue', Helvetica, Arial, sans-serif` |
| 代码字体栈 | `'SF Mono', 'JetBrains Mono', 'Fira Code', Consolas, 'Liberation Mono', Menlo, Courier, 'PingFang SC', 'Microsoft YaHei'` |
| 品牌字体 | `'Montserrat'`（300/400/500），品牌字标实际为 SVG Wordmark（鲸鱼 + "deepseek" + HARNESS 徽标，`currentColor`） |
| 正文档 | 默认 14px / 行高 24px；由 `--dsh-content-font-size`（10–22，默认 14）+ `--dsh-content-font-delta = size - 14px` 驱动，行高恒为 `24px + delta` |
| 次级档 | `min(size-1, max(13, size-2))`，默认 **13px**；行高 `18px + delta-secondary`（行内）或 24px（行标题） |
| 标题阶梯 | h1 21/30 700；h2 19/28 700；h3 18/26 700；h4 14/24 600 |
| 品牌名 | 18px / 24px 高 / weight 600 / letter-spacing 0.04em |
| 数字 | 用量/计时使用 `font-variant-numeric: tabular-nums` |
| 代码 | 代码设置独立字号（默认 11px，10–16 可调） |

### 4.4 关键组件尺寸表

| 组件 | 尺寸/样式（源码实测） |
|------|------------------------|
| 侧栏容器 | `padding: 6px 8px`；字号 14px；`--dsh-sidebar-inline-padding 8px`、`--dsh-sidebar-row-padding 12px`、`--dsh-sidebar-label-gap 6px`、`--dsh-sidebar-paint-inset 3px`（行左右各 3px 透明框，背景只涂内部） |
| 品牌行 | 高 60px；`padding: 8px 0 8px 8px`；图标-文字 gap 5px；字标高 24px |
| 面板图标按钮 | 28×28，圆角 8（sm），图标色 label-secondary，hover 交互底；收起轨 36×36，圆角 12（md），图标色 label-primary |
| 新建会话 | 高 38px，圆角 12，`padding: 8px 12px`，描边 `0.5px border-l3`，底 `button-elevated-fill`，14/22 wt500，hover `button-floating-hover`；左右外边距 `4px`，下外边距 6px；hover/focus 时右侧 `⌘N` 淡入 + 8px 右侧渐隐遮罩 |
| 侧栏分组头（Workspace） | 35–36px 行高（`--workspace-toolbar-height: 36px`），左内边距 12px，文字 label-tertiary |
| 面板/会话行 | 最小高 32px，圆角 12，`padding: 5px 9px`（=12−3），gap 6，文字 14/20；hover 与 selected 均用 `interactive-bg-hover`；左侧 16px 图标位（folder / session 图标）tertiary 色；行尾时间 12/18 tabular-nums |
| 设置行 | 高 42px，圆角 12，`padding: 0 9px`，gap 6，14/22 |
| 会话标题栏 | 高 40px（10 上内边距 + 30 标题行）；含 tab 时 76px；`padding: 10px 28px 0 20px`，底边 `0.5px border-l3`；标题集群 gap 10 |
| 聊天滚动区 | `padding: 16px calc(16px + 16px)`（侧向 = 清除 16 + 16）；`overscroll-behavior-y: none` |
| 聊天列宽 | `--dsh-chat-content-width = clamp(680px, 列宽×0.64, 880px)`；输入卡最大宽 = 列宽 + 32px（默认 912px） |
| 流内间距 | 过程行之间 4px；助手回复前后 12px；turn-process 行后 16px；steering 首行占位 44px |
| 用户气泡 | 最大宽 `min(列宽×0.702, 82%)`；圆角 20（xl）；`padding: 10px 16px`；14/22；白底预换行（`white-space: pre-wrap`）；气泡栈 gap 8；整行右对齐、行 gap 6 |
| 附件卡 | 240×64，圆角 16，`0.5px border-l2`，`padding: 8px 12px`，图标 28，文件名 14/22 wt500，元信息 12/15 |
| 助手正文 | 全宽；14/24；块间距 16px；操作行 `margin-top: 16px`；中断标记 11/18 灰底圆角 8 |
| 工具/过程行 | 高 24px，左 16px 图标盒（内 14px 字形）后 gap 6 → 标题 13/24 tertiary；hover 升 secondary（100ms）；嵌套行 `margin-left: 22px; padding-left: 8px; border-left: .5px border-l2`，行间 gap 4 |
| 思维链行 | 同过程行几何，标题"思考"；展开后的正文 13/24 secondary |
| 运行中状态 | 行高 28px（`margin-top: 4px`），14px 图标盒 + 6px gap；文字 `font-size: 12px`、行高 22、颜色 `label-deep-diving` + shimmer；上方 `0.5px` 分隔线（`border-l1 75% mix l2`），位于 -4px 处，随内容出现/消失 160ms 淡入 |
| 输入卡片 | 圆角 **28px**（radius-panel）；`padding-top: 8px`；内 gap 12px；底 `input-major`；阴影 `elevation-soft`（0.5px 描边含在阴影内，描边色绑定 `border-l2`）；14/24；side clearance 16px，底部内边距 4px |
| 输入草案区 | docked 最小高 36px（单行 24 + 4 上内边距 → 文字 `padding: 4px 8px 0 14px`）；Hero 最小高 52px；最大高度按 14 行；占位色 `label-caption`；caret 色 `state-business-primary`；Hero 占位可 2 行截断 |
| 输入工具行 | `padding: 4px 8px 8px`，wrap，`justify-content: space-between`，gap 12；左组（+ / Plan / Read-only）gap 12；右组（模型 / 发送）gap 12，`margin-left: auto`；容器宽 <560px 时 gap 收 8 |
| 工具行 + 按钮 | 32×32 正圆（`999px` + `corner-shape: round`），底 `--dsw-specific-selector`，图标 label-primary；hover `interactive-bg-hover-solid`；禁用 opacity .5 |
| 模式/模型 chip | 高 28px，圆角 8，`padding: 0 20px 0 8px`（自带 12px 下拉箭头在 right 4px），13/20 wt500，色 label-secondary，hover 交互底；模型 trigger `padding: 0 4px 0 8px`、gap 4、max-width 360 |
| 发送按钮 | 32×32 正圆，底 `button-info-fill`（浅 #418CE6 / 深 #7AAAFF），图标 `label-on-color` 白；hover `button-info-hover`；禁用 opacity .4；发送中保持满色 + 旋转 800ms 弧线 |
| 审批卡片 | 容器 `padding: 8px 32px 12px`；卡片 `max-width: 列宽`，**1px 实线 `state-warn-secondary`**（rgb 247,173,49）+ 圆角 20 + 底 `input-major` + 阴影 `shadow-lv2`；提示条 `padding: 10px 16px`，底 `warn-tertiary`，字 `warn-primary`，13/18；正文 `padding: 12px 16px 0`，gap 6；标题 15/24 wt500；命令预览用代码字体 |
| 错误行 | `grid: 10px 1fr auto`，gap 8；圆点 8px 红；标题 13/20 wt600 `state-error-primary`；说明 13/20 label-secondary；错误码用代码字体 |
| 菜单表面 | 圆角 16（紧凑 12）；底 `rgba(252,253,254,.7)` + `backdrop-filter: blur(40px) saturate(150%)`（源站 CSS 对照；Avalonia 无 backdrop-filter，用半透明底 + 浮层 `BlurEffect` 近似，见 §5.7 差异表）；阴影 `elevation-prominent`（0.5px `border-l1` 发丝 + 两层柔光）；内边距 4px；行高 34px；最小宽 144，最大 360（更多菜单 288） |
| 对话框 | 遮罩 `bg-mask-1`（+ `mask-blur`），`padding: 24px`；卡片宽 `min(380px, 100%)`，gap 20，prominent 阴影 |
| 阴影阶梯 | `shadow-lv1 0 2px 4px rgba(0,0,0,.05)`；`lv2 0 4px 12px rgba(0,0,0,.02), 0 2px 8px rgba(0,0,0,.04)`；`lv3 0 0 1px rgba(0,0,0,.2), 0 0 4px rgba(0,0,0,.02), 0 12px 32px rgba(0,0,0,.08)`；`elevation-soft = stroke + 0 4px 16px .03 + 0 0 24px .03` |
| 滚动条 | 宽 5px；thumb `scrollbar-bg-l1`，hover `scrollbar-hover-l1`；侧栏与浮层用 l2 组；侧栏非指针悬停时 thumb 透明 |

### 4.5 关键视觉状态

| 状态 | 视觉表现 |
|------|----------|
| **空态 Hero**（无会话/新会话） | 主区垂直水平居中，左右 padding 24；栈 gap 12：标题行（鲸鱼 24px + 标题 **「探索未至之境」** 26/32 wt500，gap 10，标题右上角 mono 小徽标「预览版」：12/18 wt500、圆角 999、底 `state-business-tertiary`、色 `label-primary-bluish`、`0.5px` 描边 hover 底；hover 鲸鱼缓慢摆尾 1.6s）→ 工作区行（左 8 padding，28px 高，13/20 wt500，透明底，hover 交互底，文案「选择工作区」/当前工作区名；max-width 360）→ 输入卡片（Hero 态最小高 52px，占位两行截断：「描述你想要构建的内容, / 调用指令, @ 文件或对话」） |
| **空闲会话** | 输入卡片贴底，滚动区底部对齐；工具行左侧 + 模式 chip，右侧模型 chip + 发送（无内容时发送禁用 opacity .4）；占位「发消息或创建任务, / 调用指令, @ 文件或对话」 |
| **发送中** | 用户气泡立即出现在流尾；发送按钮保持满色并显示旋转弧（800ms/圈）；`data-sending` |
| **AI 流式输出** | 助手正文逐字追加，正文色 label-primary；同时尾部显示运行态：`0.5px` 分隔线 + 鲸尾图标 + 中文文案 **「深度求索中，用时 0:07 ···」**（无起始时间时为「深度求索中」），12/22，`label-deep-diving` 色 + shimmer；生成中发送键切换为「停止生成」 |
| **思考中（展开）** | 过程行 tertiary 色，展开后内容 13/24 secondary，与正文间 4px/16px 间距规则同源 |
| **工具调用** | 折叠行（24px，图标 + 名称 + 状态）；运行中图标旋转、完成后转 success 绿；展开显示参数/输出块（代码块底 `markdown-code-block`）；同一工具多行缩进 22px，4px 间距 |
| **审批请求** | 聊天流底部插入审批卡片（与输入卡同轴居中）：橙色 1px 边框 + 橙底提示条（图标 + 警示文案）+ 标题 15/24 wt500 + 命令预览；底部右侧按钮组：**「拒绝」（outline 描边，倒计时文案 `拒绝 (Ns)`）+「允许」（primary，浅色=墨色底白字 / 深色=白底黑字）**，可附「允许一次」；处理中按钮进入 pending，处理完卡片保留、按钮禁用、提示条改中性色；右侧按钮按 variant 规范：md 高 36、圆角 12、`padding: 0 14px`、14/22（sm 变体 28 高 / 12px / 圆角 8） |
| **审批被拒/出错** | 提示条改用错误色或中性色，按钮禁用；追加一行错误说明（13/20 secondary） |
| **轮次错误** | 错误行：8px 红点 + 红色粗体标题 + 灰色消息 + 右侧错误码；无气泡底 |
| **停止生成** | 运行态替换为操作行；助手尾部出现 11/18 灰底"已中断"标记；`turn.end status=stopped` |
| **hover / 焦点 / 选中** | 行 hover 交互底 6%（深 8%）；焦点 `2px` 蓝色环（内缩 2px）；选中行同 hover 底且无额外描边；键盘聚焦与指针点击分离（指针点击不显示环） |
| **主题切换** | 等价 `body[data-ds-dark-theme]` 的整体换肤：`Application.Current.RequestedThemeVariant = Dark`，所有 `{DynamicResource …}` 一次性切到 Dark 字典，无需逐控件改动；侧栏底色、气泡、输入卡、代码块、审批条同步切换 |
| **窄屏（<768）** | 侧栏变抽屉：覆盖在主列之上（z 序 71）并叠遮罩（bg-mask-1 + 模糊近似）；主列被遮罩拦截点击；<1024 收为 56px 图标轨（行 36×36 居中、圆角 12） |

### 4.6 文案基线（中文，取自源 locale 字典）

| 位置 | 文案 |
|------|------|
| 侧栏新建按钮 | `新建会话`（hover 右侧提示 `⌘N` 等价快捷键） |
| 侧栏分组头 | `工作区` / `会话`；空列表 `暂无会话`；搜索占位 `搜索会话名称` |
| Hero 标题 / 徽标 / 工作区行 | `探索未至之境` / `预览版` / `选择工作区` |
| 输入占位 | Hero：`描述你想要构建的内容, / 调用指令, @ 文件或对话`；会话内：`发消息或创建任务, / 调用指令, @ 文件或对话`；无工作区：`选择一个工作区开始` |
| 运行态 | `深度求索中` / `深度求索中，用时 {m:ss} ···` |
| 输入按钮提示 | `发送消息` / `停止生成` / `继续生成` / `正在发送消息` |
| 审批 | `允许` / `允许一次` / `拒绝` / `拒绝 ({seconds}s)` |
| 侧栏开关 | `收起侧边栏` / `打开侧边栏` |
| 会话标题默认 | `新会话`（内容为空时 `未命名`） |

---

## 5. 前后端连接点契约（Avalonia 进程内服务 · `IHarnessBackend`）

定位：**单进程、无端口、无网络、无序列化边界**。UI（`HmiBuilder`）只引用 `HmiBuilder.Core` 的接口、DTO 与事件记录；`HmiBuilder.Core` 内提供 `ScriptedHarnessBackend`（确定性脚本 mock：内存存储 + `Channel` 事件 + `Task.Delay` 节奏，零 IO）。未来接入真实后端只需替换 `IHarnessBackend` 实现，View / ViewModel 零改动。

### 5.0 工程与依赖方向

```
HmiBuilder (Avalonia 12, MVVM)
   │  仅引用 Core 的接口 / DTO / 事件记录；不出现 ScriptedHarnessBackend 具体类型
   ▼
HmiBuilder.Core (net10.0 类库，零 UI 依赖)
   ├─ Abstractions/IHarnessBackend.cs
   ├─ Models/*.cs          (DTO records + 枚举)
   ├─ Events/BackendEvent.cs (11 类事件 record)
   ├─ Errors/HarnessException.cs + HarnessErrorCode
   └─ Mock/ScriptedHarnessBackend.cs (唯一实现：内存 + 脚本流式)
HmiBuilder.Tests (xunit 2.9.x + Avalonia.Headless.XUnit 12.0.4)
   ├─ Core 契约 / 4 剧本 / 错误分支 / 120s 超时单测（TimeProvider 注入）
   └─ Headless 冒烟（窗口构建、ThemeVariant 切换、Hero↔会话切换）
```

### 5.1 DTO 与枚举（`HmiBuilder.Core.Models`）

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
public sealed record SettingsDto(ThemeMode Theme, int ContentFontSize /*10..22*/, string ModelId);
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
    public string? Text { get; init; }            // Text / Reasoning 的当前累计文本
    public NodeStatus? Status { get; init; }      // Tool / Approval
    public ToolInfoDto? Tool { get; init; }
    public ApprovalDto? Approval { get; init; }
    public ErrorInfoDto? Error { get; init; }
}

public sealed record BootstrapDto(string UserName, IReadOnlyList<WorkspaceDto> Workspaces,
    IReadOnlyList<ModelDto> Models, SettingsDto Settings, string ActiveWorkspaceId);
public sealed record SessionDetailDto(SessionDto Session, IReadOnlyList<ChatNodeDto> Nodes);
public sealed record TurnHandleDto(string TurnId, ChatNodeDto UserNode);
```

### 5.2 服务接口（`HmiBuilder.Core.Abstractions`）

```csharp
public interface IHarnessBackend
{
    // —— 首屏 ——
    Task<BootstrapDto> GetBootstrapAsync(CancellationToken ct = default);

    // —— 会话 CRUD ——
    Task<IReadOnlyList<SessionDto>> ListSessionsAsync(string? workspaceId = null, CancellationToken ct = default);
    Task<SessionDto> CreateSessionAsync(string? workspaceId = null, string? title = null, CancellationToken ct = default);
    Task<SessionDetailDto> GetSessionAsync(string sessionId, CancellationToken ct = default);
    Task<SessionDto> RenameSessionAsync(string sessionId, string title, CancellationToken ct = default);
    Task DeleteSessionAsync(string sessionId, CancellationToken ct = default);

    // —— 对话轮次 ——
    Task<TurnHandleDto> SendMessageAsync(string sessionId, string text, string? modelId = null, CancellationToken ct = default);
    IAsyncEnumerable<BackendEvent> SubscribeEventsAsync(string sessionId, string? turnId = null, CancellationToken ct = default);
    Task StopTurnAsync(string turnId, CancellationToken ct = default);
    Task ResolveApprovalAsync(string turnId, string approvalId, ApprovalDecision decision, CancellationToken ct = default);

    // —— 设置 ——
    Task<SettingsDto> GetSettingsAsync(CancellationToken ct = default);
    Task<SettingsDto> UpdateSettingsAsync(SettingsPatch patch, CancellationToken ct = default);
}
```

约定（进程内语义，替代原网络语义）：

- **调用线程**：所有方法任意线程可调；`*Async` 返回的 `Task` 在线程池完成，**结果不保证在 UI 线程**——ViewModel 在 `await` 之后用 `Dispatcher.UIThread.InvokeAsync` 改 UI 绑定集合。
- **事件流载体**：`SubscribeEventsAsync` 返回 `IAsyncEnumerable<BackendEvent>`，由内部 `Channel<BackendEvent>`（unbounded）驱动；**每个会话同一时刻只保留一个活动订阅**，重复调用会取消前一个（后者生效）。`turnId = null` 表示订阅该会话"当前进行中的轮次"，若无进行中轮次则流立即正常结束（空流，不抛异常）。
- **不丢事件**：`SendMessageAsync` 内部先注册 channel 再启动脚本任务，因此"返回后立刻 `await foreach`"不会漏掉 `turn.start`；UI 拿到 `TurnHandleDto` 后即可把 `UserNode` 落到列表，再消费事件。
- **列表与标题刷新**：无独立"列表变更"事件；UI 在 `turn.end`、`CreateSessionAsync`、`RenameSessionAsync`、`DeleteSessionAsync` 之后重新 `ListSessionsAsync` 并更新侧栏与窗口标题（内存实现开销可忽略）。
- **取消**：所有 `CancellationToken` 必须被尊重（`Task.Delay(…, ct)`、channel 读写）；`SubscribeEventsAsync` 的 `ct` 触发即结束枚举并完成 channel。
- **空态判定**：`ListSessionsAsync` 为空 → Hero；有会话但 `Nodes` 为空 → 同款 Hero。
- **并发**：`ScriptedHarnessBackend` 以 `lock`/`ConcurrentDictionary` 保护会话状态；单会话内脚本顺序执行，多会话可并行。

### 5.3 事件模型（`HmiBuilder.Core.Events`，11 类，语义与源事件一一对应）

```csharp
public abstract record BackendEvent(string Type);

public sealed record TurnStartEvent(string TurnId, string AssistantNodeId)               : BackendEvent("turn.start");
public sealed record ReasoningStartEvent(string NodeId)                                 : BackendEvent("reasoning.start");
public sealed record ReasoningDeltaEvent(string NodeId, string Text)                    : BackendEvent("reasoning.delta");
public sealed record TextDeltaEvent(string NodeId, string Text)                         : BackendEvent("text.delta");
public sealed record ToolStartEvent(string NodeId, ToolInfoDto Tool)                    : BackendEvent("tool.start");
public sealed record ToolDeltaEvent(string NodeId, string Text)                         : BackendEvent("tool.delta");
public sealed record ToolEndEvent(string NodeId, NodeStatus Status, string? Output)     : BackendEvent("tool.end");
public sealed record ApprovalRequestEvent(string NodeId, ApprovalDto Approval)          : BackendEvent("approval.request");
public sealed record ApprovalResolvedEvent(string NodeId, string ApprovalId, ApprovalDecision Decision)
                                                                                        : BackendEvent("approval.resolved");
public sealed record TurnEndEvent(string TurnId, TurnEndStatus Status, int DurationMs)  : BackendEvent("turn.end");
public sealed record ErrorEvent(string? NodeId, string Code, string Message)            : BackendEvent("error");
```

**触发时序（单轮，按剧本分支）**

```
SendMessageAsync ──► [user node 已落库] ──► Channel<BackendEvent>
   turn.start(turnId, assistantNodeId)
     ├─ 剧本1 文本：text.delta … ─► turn.end(Done)
     ├─ 剧本2 思考：reasoning.start ─ reasoning.delta … ─ text.delta … ─ turn.end(Done)
     ├─ 剧本3 工具：tool.start ─ tool.delta … ─ tool.end(Done) ─ text.delta … ─ turn.end(Done)
     ├─ 剧本4 审批：tool.start ─ approval.request ─┐
     │      ResolveApprovalAsync(Allow/AllowOnce) ─┴─► approval.resolved ─ tool.end(Done) ─ text.delta ─ turn.end(Done)
     │      ResolveApprovalAsync(Deny) / 120s 超时 ─► approval.resolved ─ tool.end(Error) ─ text.delta("已跳过该命令") ─ turn.end(Done)
     └─ 错误：error(code,message) ─► turn.end(Error)
StopTurnAsync(turnId) ──► 取消脚本 ct ──► turn.end(Stopped)（保留已生成文本）
```

UI 侧 `switch (evt)` 落点（对应 §4.5 视觉状态）：

| 事件 | UI 动作 |
|------|---------|
| `turn.start` | 插入空助手节点；显示运行态（「深度求索中…」/计时启动，`RunningStatusViewModel`） |
| `reasoning.start` | 插入折叠思考行（running 图标） |
| `reasoning.delta` | 追加思考文本（折叠区/展开区） |
| `text.delta` | 追加助手正文（Markdown 增量重排），在尾部跟随状态下自动滚动到底 |
| `tool.start` | 插入工具行（24px、旋转图标） |
| `tool.delta` | 追加工具输出（展开区） |
| `tool.end` | 图标停转并按 `Status` 着色（Done→success 绿 / Error→error 红） |
| `approval.request` | 插入审批卡片（按钮可用、启动倒计时文案） |
| `approval.resolved` | 卡片按钮禁用、提示条转中性/错误色、显示决定结果 |
| `turn.end` | 移除运行态、显示操作行、会话 `Status=Idle`、刷新侧栏会话列表与窗口标题 |
| `error` | 插入/更新错误行（`NodeKind.Error`）；结束时同步移除运行态 |

### 5.4 错误模型（`HarnessException`，替代原网络状态码）

```csharp
public enum HarnessErrorCode { BadRequest, NotFound, TurnRunning, ApprovalClosed, Internal }

public sealed class HarnessException : Exception
{
    public HarnessErrorCode Code { get; }
    public HarnessException(HarnessErrorCode code, string message, Exception? inner = null)
        : base(message, inner) => Code = code;
}
```

| Code | 触发场景 | UI 处理 |
|------|----------|---------|
| `BadRequest` | 文本为空/仅空白、`contentFontSize` 不在 10–22、`modelId` 不存在 | Toast / 内联提示；发送按钮复位接收态 |
| `NotFound` | `sessionId` / `turnId` / `approvalId` 不存在 | 提示并回退到空态 Hero（或关闭审批卡） |
| `TurnRunning` | 该会话已有进行中的轮次时再发消息 | 本地亦应事先禁用发送；收到则复位并提示 |
| `ApprovalClosed` | 审批已处理/已超时，再次提交决定 | 保持卡片已处理态，静默忽略并记日志 |
| `Internal` | 兜底（脚本异常等） | Toast + 追加错误行 |

分工：**方法调用失败 → 抛 `HarnessException`；模型/脚本运行期失败 → 事件流 `error`（不抛）**。两条通道互不替代。

### 5.5 最小可用逻辑（`ScriptedHarnessBackend`，零 IO）

- **内存存储**：`ConcurrentDictionary<string, SessionState>`（会话 → 节点列表 + 状态 + 轮次计数）；进程退出即清空。启动种子：1 个默认工作区（`工作区`）、2 个模型（`deepseek-v3`、`deepseek-r1`）、0 个会话（故首屏必落 Hero）。
- **`SendMessageAsync` 校验**：空/空白文本 → `BadRequest`；会话 `Running` → `TurnRunning`；会话不存在 → `NotFound`。通过后写 user 节点、分配 `TurnId` 与 `AssistantNodeId`、挂 channel、后台启动脚本、返回 `TurnHandleDto`。
- **4 种剧本（按会话内轮次 `n % 4`，`n` 从 0 起）**：
  1. **文本回复**：`turn.start` → 分块 `text.delta`（Markdown：标题 + 段落 + 代码块 + 列表）→ `turn.end(Done)`；
  2. **思考 + 回复**：`reasoning.start` → 2–3 句 `reasoning.delta` → `text.delta` → `turn.end(Done)`；
  3. **工具调用**：`tool.start(read_file)` → `tool.delta` 若干行 → `tool.end(Done)` → `text.delta` 总结 → `turn.end(Done)`；
  4. **需审批**：`tool.start(run_command, "rm -rf ./tmp/cache")` → `approval.request` → `Task.WhenAny(决定任务, 120s 超时)`：`Allow/AllowOnce` → `tool.end(Done)` + `text.delta` + `turn.end(Done)`；`Deny`/超时 → `tool.end(Error)` + `text.delta("已跳过该命令")` + `turn.end(Done)`。决定后再次提交 → `ApprovalClosed`。
- **节奏**：每块 `await Task.Delay(35, ct)`，块长 2–6 字符；单轮总时长 1.5–4s，便于肉眼观察流式与运行态。
- **错误触发**：用户文本以 `/error` 开头，或 `modelId == "mock-error"` → `turn.start` 后直接 `error("TurnError", "模拟错误：请求失败")` → `turn.end(Error)`（验收 P0-10）。
- **停止**：`StopTurnAsync` 取消该轮 `CancellationTokenSource` → 补发 `turn.end(Stopped)`，节点保留已生成内容。
- **审批超时**：`Task.Delay(TimeSpan.FromSeconds(120), timeProvider, ct)`；`TimeProvider` 由构造注入（生产 `TimeProvider.System`，测试 `FakeTimeProvider`）。
- **标题与时间**：`UpdatedAt` 在 `turn.end` 时刷新；创建会话时 `Title` 为空则 `"新会话"`，首条用户消息后若仍为默认占位则取该消息前 24 字（空会话显示 `"未命名"` 由 UI 侧判定）。

### 5.6 前端（Avalonia）接入约定

- **依赖注入**：`App.axaml.cs` 在 `OnFrameworkInitializationCompleted` 中组装：`ServiceCollection` 注册 `IHarnessBackend → ScriptedHarnessBackend(TimeProvider.System)` 单例，注册 `ShellViewModel`、`SidebarViewModel`、`ChatViewModel`、`ComposerViewModel`、`SettingsViewModel`、`ThemeService` 等；`MainWindow.DataContext = rootVm`。引入 `Microsoft.Extensions.DependencyInjection` 为可选便利，VM 构造器直接注入 `IHarnessBackend` 亦可。
- **View 只绑 VM**：`.axaml` 里不出现 `IHarnessBackend`/`ScriptedHarnessBackend` 引用，不写业务分支；`code-behind` 仅保留纯视图职责（滚动跟随、焦点、尺寸测量）。
- **VM 规范**：`ObservableObject` + `[ObservableProperty]` / `[RelayCommand]`（CommunityToolkit.Mvvm 8.4.2）；消息集合用 `ObservableCollection<ChatNodeViewModel>`；异步命令用 `AsyncRelayCommand` 并传 `CancellationToken`；UI 线程回封统一 `Dispatcher.UIThread.InvokeAsync`。
- **事件消费**：`ChatViewModel` 以长生命周期任务 `await foreach (var e in backend.SubscribeEventsAsync(sessionId, ct))` 消费，`switch` 表达式分发；切会话时先取消旧订阅再建新订阅；`turn.end` 后调用刷新命令。
- **主题与字号**：`ThemeService` 把 `SettingsDto.Theme` 映射为 `Application.Current.RequestedThemeVariant`（Light/Dark/System），`ContentFontSize` 写到 `App` 级 `DynamicResource` 供正文/次级/输入框统一读取；`UpdateSettingsAsync` 成功后同时落本地 `settings.json`（路径：Windows `%APPDATA%\HmiBuilder\`，macOS `~/Library/Application Support/HmiBuilder/`，Linux `~/.config/HmiBuilder/`），启动时先读本地值再拉 `GetBootstrapAsync`，避免启动闪白；写盘失败不阻塞 UI（仅日志）。
- **视觉 token 落地**：见 §5.7 映射表——一律 `{DynamicResource dsw-…}`，**控件内禁止裸色值**。
- **空态**：`ShellViewModel` 以 `Sessions.Count == 0` 或「当前会话 `Nodes.Count == 0`」判定 Hero。

### 5.7 源站 CSS 事实 → Avalonia 12 落地映射

| 源应用（CSS/DOM） | Avalonia 12 落地 |
|--------------------|------------------|
| `--dsw-*` / `--dsh-*` token；`body[data-ds-dark-theme]` | `Styles/Tokens.Light.axaml` / `Tokens.Dark.axaml` 放入 `ResourceDictionary.ThemeDictionaries`（`ThemeVariant.Light` / `ThemeVariant.Dark`）；控件一律 `{DynamicResource dsw-alias-label-primary}` |
| 主题切换 | `Application.Current.RequestedThemeVariant = ThemeVariant.Dark/Light/Default`；`DynamicResource` 全量联动，不逐控件改色 |
| `grid-template-columns` 三栏 + 拖拽手柄 | `Grid` 三列 + `ColumnDefinition.Width`（`GridLength(px)`）；自绘 8px `Thumb`/`Border`（`Cursor = new Cursor(StandardCursorType.SizeWestEast)`）；折叠动画 `Transitions` 0.3s + `CubicEaseOut` 近似 `cubic-bezier(.4,0,.2,1)` |
| 尺寸常量（280/264/420/56/400/300；行高 32/38/42/24；圆角 28/20/16/12/8/4） | 直接转 `Width`/`MinWidth`/`MaxWidth`/`Height`/`MinHeight`/`CornerRadius`（px 等值） |
| 字体栈、字号 14/24、次级 13、标题阶梯、`tabular-nums` | `FontManagerOptions.DefaultFamilyName` 指定系统栈回退；`FontSize` + `TextBlock.LineHeight=24`；正文字号绑 `ContentFontSize`；等宽数字用 `FontFeatures`（不支持则退化为等宽字体族） |
| `box-shadow`（lv1/lv2/lv3、elevation-soft/prominent） | `BoxShadow` 属性（`0 2 4 0 #0D000000` 等）；0.5px 发丝描边用 `BorderThickness=0.5` + `BorderBrush` |
| 正圆按钮 32×32 / 徽标 pill | `CornerRadius="16"`（= 宽/2）；`CornerRadius` 填半高 |
| `backdrop-filter: blur(40px) saturate(150%)` | Avalonia 无 backdrop-filter：菜单用半透明底（约 `#B3FCFDFE`）+ 浮层 `BlurEffect`（`Radius≈24`）近似，记为已知差异 |
| `corner-shape: superellipse(1.5)` | 不支持 → 普通圆角（已知差异，验收容差内） |
| `::-webkit-scrollbar` 5px 皮肤 | 覆写 `ScrollBar` 样式：`Width=5`、thumb 圆角 2.5、hover 显现 |
| Markdown 渲染 | 轻量自实现管线 → 标题 h1–h4 按 §4.3 阶梯、段落、列表、加粗/斜体、行内代码、代码块（底 `markdown-code-block`、`CornerRadius=12`、等宽 `SelectableTextBlock`）；只读文本用 `SelectableTextBlock` |
| TextShimmer（「深度求索中」） | `LinearGradientBrush` + `Animation`（或 `Opacity` 1.2s 往返脉冲近似） |
| 鲸尾摆动 / 图标旋转 | `RotateTransform` + `DoubleAnimation`（`IterationCount=Forever`）；尊重系统"减弱动态效果" |
| 滚动到底 / 跟随尾部 | `ScrollViewer.ScrollChanged` 判定距底阈值（≈ 48px），仅当跟随态时自动 `<ScrollToEnd>` |
| 事件流中断 | 进程内无断线概念；`SubscribeEventsAsync` 因异常结束 → `GetSessionAsync` 全量刷新兜底并解除运行态 |

---

## 6. 验收标准（Avalonia 本地桌面 · 界面相似度优先）

| 维度 | 通过条件 |
|------|----------|
| 启动 | `dotnet run --project src/HmiBuilder` 直接出原生窗口（默认 1440×900，最小 960×640）；进程不监听任何端口、不发起任何网络请求 |
| 布局 | 1440×900 窗口下侧栏 280±1px、聊天列宽 = `clamp(680, 64%, 880)`、输入卡圆角 28、标题栏 40px；窗口拉窄 <1024 侧栏收 56px 轨；<768 侧栏出抽屉 + 遮罩 |
| 配色 | 浅/深两套下 §4.2 全部关键表面取色一致（bg-base、sidebar-fill、bubble、input-major、审批条、发送按钮、链接、三级文字、四级边框）；`ThemeVariant` 切换即时全量换肤，无残留浅色块 |
| 排版 | 正文 14/24、次级 13、标题阶梯 21/19/18/14、品牌 18/24 wt600、代码等宽栈与 §4.3 一致；设置改字号 10–22 后正文/次级联动 |
| 组件几何 | §4.4 表格抽检 ≥15 项（新建会话 38、侧栏行 32、设置行 42、工具行 24、审批条 10/16、圆形按钮 32、chip 28、菜单行 34） |
| 视觉状态 | §4.5 全部状态可由 `ScriptedHarnessBackend` 触发并在窗口内截屏留存（Hero / 空闲 / 发送中 / 流式运行态 / 思考折叠 / 工具行 / 审批未决→已决 / 拒绝分支 / 错误行 / 停止生成 / hover 焦点） |
| 交互 | 新建/切换/重命名/删除会话、发送、流式渲染、停止、审批两分支、模型切换、主题/字号切换、设置页进出、快捷键（新建会话） |
| 契约 | `IHarnessBackend` 全部方法 + 11 类事件按 §5.2–5.3 命名与语义实现；失败经 `HarnessException(Code)` 抛出并被 UI 正确提示；UI/View 层不出现 `ScriptedHarnessBackend` 具体类型引用 |
| 测试 | `dotnet test` 全绿：Core 契约/4 剧本/错误分支/120s 超时（`FakeTimeProvider`）单测；`Avalonia.Headless.XUnit` 冒烟覆盖主窗口构建、主题切换、Hero→会话切换 |
| 跨平台 | `dotnet build -c Release` 零错误；本机（macOS）运行通过；Windows/Linux 保证可构建（有条件则各跑一次冒烟） |
| 主题持久化 | 改主题/字号后关闭重开，外观偏好恢复（`settings.json`）；会话数据按 §7 假设重置为空 |

---

## 7. 已做假设与待确认问题

**假设（可直接按此实现，无需等待答复）**

1. 交付形态为**跨平台本地桌面应用**（.NET 10 + Avalonia 12 原生控件、单进程、单窗口）；不使用 WebView/内嵌网页，不复刻 macOS 原生窗口毛玻璃（深色侧栏用 `rgb(27,27,28)` 不透明底，等价于源应用"全屏不透明"分支观感）。
2. 无端口 / 无网络 / 无代理：UI 与逻辑以 `IHarnessBackend` 进程内调用 + `IAsyncEnumerable<BackendEvent>`（`Channel` 承载）连接；不引入任何网络协议层或协议兼容层，不启动本地服务。
3. 会话与消息数据**仅内存**（进程存活期有效，退出即清空）；仅外观设置（主题/字号/模型）落本地 `settings.json` 以便重启恢复。
4. 字体使用系统字体栈（`FontManagerOptions` 指定默认族与回退链），不自托管 Montserrat；品牌字标沿用源 Wordmark 的 SVG 路径（MIT，保留署名）转 Avalonia `StreamGeometry`/`Path` 资源。
5. 输入框用 Avalonia `TextBox`（`AcceptsReturn=true`、`TextWrapping=Wrap`、自增高 + 最大 14 行内置滚动）；视觉按 §4.4 输入草案区对齐（14/24、内距 4/8/0/14、docked 最小高 36、Hero 52）。
6. 消息流不做虚拟化（对话规模小）；Markdown 用轻量自实现渲染（标题/段落/列表/加粗/斜体/行内代码/代码块/分隔线/引用即可）；不追求折叠动画完整时序，保留 4/12/16px 间距与 24px 行高。
7. 右侧栏默认不显示（0 宽，P2 占位）；拖拽手柄逻辑按 §4.1 尺寸实现但默认不可见。
8. 附件/图片（源 `ui-attachment`）不在 P0/P1 范围：输入卡片"+"按钮保留视觉与点击态，不弹真实文件选择面板（P2 再议）。

**待在实现中确认（不阻塞开发）**

1. 跨平台验收以本机（macOS）为主；Windows/Linux 仅保证 `dotnet build` 通过（无环境时不做运行时验收）。
2. 品牌 Wordmark 路径较长（约 180×24 viewBox）：转 `StreamGeometry` 后需核对渲染与源一致。
3. 毛玻璃近似参数（半透明底 alpha / `BlurEffect` 半径）以观感对齐为准，允许微调并记入差异清单。
4. 若目标平台 `FontFeatures` 不支持 `tabular-nums`，退化为等宽字体族（视觉差异可接受）。
5. 窗口标题栏采用系统默认（`ExtendClientAreaToDecorationsHint` 不做自定义标题栏）；若后续要求与源应用一致的隐藏式标题栏，另开 P1 需求。
