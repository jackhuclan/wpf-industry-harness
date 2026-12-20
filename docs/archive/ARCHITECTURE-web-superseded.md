# 系统架构设计：DeepSeek Harness UI 复刻版（`dsh_ui_clone`）

- 作者：架构师 高见远（software-architect）
- 输入：`docs/PRD.md`（406 行，含 §4 UI 规格 / §5 契约 / §6 验收）
- 产出范围：系统设计（Part A）+ 任务分解（Part B）
- 技术基线：前端 Vite + React 18 + TypeScript + Tailwind CSS（CSS 变量映射 `--dsw-*`）；后端 Node.js + Express（最小 REST + SSE，内存数据）；`npm run dev` 一次起前后端
- 交付文档：本文件 + `docs/sequence-diagram.mermaid` + `docs/class-diagram.mermaid`
- 目标：**界面相似度优先，基础交互闭环可用，前后端连接点清晰**

---

## 0. 阅读指南（给工程师与 QA）

| 你是谁 | 先读 | 再读 |
|--------|------|------|
| 工程师 | §0 · §1.2 关键决策 | §2 文件清单（逐文件照做）→ §3 数据结构 → §5 任务列表（按 T01→T05 实现） |
| QA | §3.4 端点表 · §3.5 SSE 事件表 | §5 各任务的"验收点" → §7 共享知识 |
| 评审 | §1.2 关键决策表 · §8 风险与待明确 | — |

**硬约束（贯穿全文）**
1. 组件内**禁止写裸色值**；颜色一律走 Tailwind token 类（`bg-app` / `text-ink-2` / `border-line-3` …），实现在 `src/styles/tokens*.css`。
2. 契约以 `shared/types.ts` 为唯一真源；前后端都 `import` 它，禁止各写一份。
3. 前后端分离进程，前端只发相对路径 `/api/*`，由 Vite 代理到 `http://localhost:8787`。
4. 最大 5 个任务（T01–T05）；任务按依赖推进，不按文件切分。

---

## 1. 实现方案与框架选型（Part A-1）

### 1.1 总体架构

```
┌──────────────────────── 浏览器 (http://localhost:5173) ────────────────────────┐
│  index.html (内联主题脚本 → 无闪白)                                              │
│    └─ src/main.tsx → src/App.tsx                                                │
│         └─ AppFrame ──┬─ Sidebar / SidebarRail         （T03 布局域）            │
│                       └─ ChatColumn ─┬─ ChatHeader                              │
│                                      ├─ Hero | ChatStream  （T04 聊天域）        │
│                                      └─ Composer                               │
│         └─ SettingsView                                （T05 设置域）            │
│   状态：src/state/store.ts (zustand，单一 store)                                 │
│   数据：src/api/client.ts (fetch) + src/api/events.ts (EventSource)             │
└───────────────┬──────────────────────────────┬─────────────────────────────────┘
                │  fetch /api/*  (JSON)        │  EventSource /api/.../events (SSE)
                ▼                              ▼
┌──────────────────────── 后端 (http://localhost:8787) ─────────────────────────┐
│  server/index.ts → server/app.ts (express)                                      │
│     ├─ routes/bootstrap · sessions · turns · settings  （T02）                  │
│     ├─ store.ts   （内存数据：workspaces/models/sessions/nodes/turns/settings）   │
│     ├─ sse.ts     （SseHub：帧缓冲 + 回放 + 心跳 15s）                            │
│     ├─ turnRunner.ts（轮次生命周期：启动 / 停止 / 审批等待）                       │
│     └─ scripts.ts （4 种脚本化剧本，稳定触发全部视觉状态，不接真模型）              │
└────────────────────────────────────────────────────────────────────────────────┘
                    shared/types.ts + shared/constants.ts（两侧共用，纯类型/常量）
```

### 1.2 关键决策表（必读）

| # | 决策 | 选择 | 理由 / 影响 |
|---|------|------|-------------|
| D1 | 仓库形态 | **单仓单 `package.json`**，`src/`（前端）+ `server/`（后端）+ `shared/`（共享类型） | 一套依赖、一个 `npm run dev`；避免 workspace 复杂度；`shared/` 被两侧相对/别名引入 |
| D2 | 语言/运行时 | TypeScript 全栈，Node 22 + `tsx` 跑后端（不预编译） | 后端零构建步骤；`tsx watch` 热重启 |
| D3 | 前端构建 | Vite 5 + `@vitejs/plugin-react`，别名 `@` → `/src`、`@shared` → `/shared` | 标准方案；SSE 走 Vite proxy 直通 |
| D4 | 样式体系 | **Tailwind 3.4 只做布局/间距/圆角/字号**；**颜色全部由 CSS 变量 token 提供**（`theme.extend.colors` 映射 `var(--dsw-*)`） | 满足"禁止裸色值"与"深色主题零组件改动"；token 与源站同名，便于逐像素校对 |
| D5 | 主题切换机制 | `body[data-ds-dark-theme]` 属性切换 + 同名 token 覆盖（**与源站选择器一致**） | 源站 token 表可近乎原样搬运；不写 `dark:` 变体 |
| D6 | 状态管理 | **zustand 4**（单 store，含 data + ui + actions） | 流式高频更新时避免 Context 全树重渲染；API 面小 |
| D7 | 流式传输 | **SSE**（原生 `EventSource`），帧带 `id:` 序号，服务端按 `Last-Event-ID` / `?from=` **回放** | 无额外依赖、单向流足够；回放解决"订阅晚于事件"与断线重连的重复/丢失 |
| D8 | 轮次启动时机 | `POST /messages` 只创建轮次（`pending`），**首个 SSE 订阅者连上后才跑脚本** | 正常路径下客户端从 seq=0 起收，天然不重复；无需"先建后重放"的对齐技巧 |
| D9 | 视觉状态驱动 | 4 种**确定性剧本**按 `轮次序号 % 4` 轮转（文本 / 思考+文本 / 工具 / 审批） | 验收 G2 可稳定复现全部状态 |
| D10 | Markdown 渲染 | `react-markdown@9` + `remark-gfm@4`，自定义 `components` 映射到 token 类 | 覆盖率与正确性优于手写解析器；代码块/行内码可直接上源站样式 |
| D11 | 图标 | **自写内联 SVG**（`src/components/icons/Icons.tsx`），零依赖 | 尺寸/线宽可控，避免引入整套图标库造成几何偏差 |
| D12 | 品牌资产 | 从 `/tmp/_dsh_src/packages/client/ui-primitives/src/client/{BrandWordmark,FishLogo}.tsx` **取 path 数据**落到 `src/components/brand/Brand.tsx`（保留 MIT 署名） | 字标是 SVG path，不依赖 Montserrat 字体 |
| D13 | 字体 | 只用系统字体栈（无 webfont） | 与源站 `--dsh-font-family-text-default` 一致；免自托管 |
| D14 | 路由 | **不引入路由库**；`store.view: 'chat' \| 'settings'` 切换主区视图 | 只有两个视图，免依赖；侧栏"设置"入口即 `setView('settings')` |
| D15 | 右侧栏/拖拽/搜索/Toast/计划卡/ContextMeter | **不做**（PRD P2），仅在 AppFrame 预留第三列注释与 `--dsw-alias-bg-mask-1` 遮罩 | 控范围；布局参数已预留 |
| D16 | 测试 | `vitest`（node 环境）：纯函数 reducer 测试 + 真实起服务（随机端口）的契约/SSE 测试 | 不引入 jsdom/supertest；后端以 `createApp().listen(0)` + 全局 `fetch` 测 |
| D17 | 主题/字号持久化 | 双写：`PUT /api/settings` + `localStorage['dsh.settings.v1']`；`index.html` 内联脚本先读本地值 | 首帧即正确主题，避免闪白（PRD §5.5） |
| D18 | 聊天列宽算法 | ChatColumn 设 `container-type: inline-size`，`--chat-w: clamp(680px, 64cqw, 880px)` | `%` 在子元素里会按各自包含块解析而失准；容器查询单位能精确对齐"输入卡 = 列宽 + 32px"（附 `%` 回退声明） |

### 1.3 目录组织

```
dsh-ui-clone/
├─ package.json  tsconfig.json  tsconfig.node.json  vite.config.ts  tailwind.config.ts  postcss.config.js
├─ index.html  .gitignore  README.md
├─ shared/                     # 前后端唯一契约源（纯类型 + 常量，无运行期依赖）
├─ server/                     # Express：index / app / store / sse / turnRunner / scripts / errors / routes
├─ src/
│  ├─ styles/                  # tokens.css  tokens-dark.css  base.css  index.css
│  ├─ api/                     # client.ts（fetch 封装）  events.ts（EventSource 封装）
│  ├─ state/                   # store.ts（zustand）
│  ├─ hooks/                   # useBootstrap / useSessionEvents / useThemeSync / useLayoutTier
│  ├─ lib/                     # eventReducer.ts  time.ts  cn.ts
│  ├─ components/
│  │  ├─ layout/ sidebar/ chat/ approval/ composer/ settings/ ui/ icons/ brand/
│  └─ copy.ts                  # 全部中文文案常量（PRD §4.6）
├─ tests/                      # helpers.ts + 3 个 *.test.ts
└─ docs/                       # PRD.md  ARCHITECTURE.md  sequence-diagram.mermaid  class-diagram.mermaid
```

### 1.4 构建与启动脚本（`package.json`）

```jsonc
{
  "name": "dsh_ui_clone",
  "private": true,
  "type": "module",
  "scripts": {
    "dev": "concurrently -k -n server,client -c magenta,cyan \"npm:dev:server\" \"npm:dev:client\"",
    "dev:server": "tsx watch server/index.ts",
    "dev:client": "vite",
    "build": "tsc -p tsconfig.json --noEmit && vite build",
    "preview": "vite preview",
    "typecheck": "tsc -p tsconfig.json --noEmit && tsc -p tsconfig.node.json --noEmit",
    "test": "vitest run",
    "test:watch": "vitest"
  }
}
```

- `vite.config.ts`：`plugins: [react()]`，`resolve.alias`（`@` / `@shared`），`server: { port: 5173, strictPort: true, proxy: { '/api': { target: 'http://localhost:8787', changeOrigin: true } } }`，以及 `test: { environment: 'node', include: ['tests/**/*.test.ts'] }`（`import { defineConfig } from 'vitest/config'`）。
- 后端 SSE 必须逐帧刷新：响应头 `Content-Type: text/event-stream; charset=utf-8`、`Cache-Control: no-cache, no-transform`、`Connection: keep-alive`、`X-Accel-Buffering: no`，并立刻 `res.flushHeaders()`。
- `strictPort: true` 让端口冲突立即报错（而非静默换端口导致代理错连）。

### 1.5 Token 落地方式

- `src/styles/tokens.css`：`:root { … }` 定义**浅色**全部 `--dsw-*` + 派生量（圆角/阴影/动效/字体/尺寸）。
- `src/styles/tokens-dark.css`：`body[data-ds-dark-theme] { … }` 只覆盖**颜色类** token（几何值不覆盖）。
- `src/styles/base.css`：字体栈变量、正文/次级字号派生、滚动条皮肤、focus ring、几个高频复合类（`.ds-menu-surface` `.ds-shimmer` `.ds-running-sep` `.ds-scroll`）。
- `src/styles/index.css`：`@import` 顺序（tokens → tokens-dark → base）+ `@tailwind base/components/utilities`。**注意**：`@import` 必须写在 `@tailwind` 之前（CSS 规范），故 `index.css` 顶部三行 import、其后三条 tailwind 指令。
- `tailwind.config.ts`：`content: ['./index.html', './src/**/*.{ts,tsx}']`，`theme.extend` 映射表见 §7.1；**不启用** `darkMode`（主题由 token 切换）。

### 1.6 后端最小逻辑（脚本化）

- `store.ts` 纯内存；进程存活期内持久，重启清空（PRD 允许）。
- 一轮对话 = `turn`：`{ turnId, sessionId, index, status: 'pending'|'running'|'done'|'stopped'|'error', startedAt, finished, frames: SseFrame[], stopRequested, approvalWaiters: Map }`。
- `scripts.ts` 四个 async 剧本函数，通过 `TurnContext` 与 runner 交互（`emit / sleep / newNode / patchNode / waitApproval`），`sleep` 在停止时抛 `StopSignal`。
- 分块节奏：每 30–50ms 推 2–6 字符；整轮 1.5–4s。
- 错误剧本：`text` 以 `/error` 开头 **或** `modelId === 'mock-error'` → 发 `error` 事件 + `turn.end(error)`。
- 审批：`waitApproval` 返回 `'allow' | 'deny'`；`POST /api/turns/:turnId/approvals/:approvalId` 决定；120s 超时自动 `deny`；停止生成时以 `StopSignal` 打断。
- 标题：`turn.end` 时若 `session.title` 仍为默认值 `新会话` 且此前无标题，则取首条用户消息前 24 字（去换行），空则 `未命名`；同时刷新 `updatedAt`。

### 1.7 前端渲染骨架（一句话版）

```
App
 └─ useBootstrap() → ready 后渲染
     └─ AppFrame(tier, sidebarCollapsed)
         ├─ Sidebar（或 SidebarRail：tier!=mobile && collapsed）
         └─ main
             └─ view==='settings' ? SettingsView : ChatColumn
                                                     ├─ ChatHeader
                                                     ├─ nodes.length===0 ? Hero(含 Composer hero) : ChatStream + Composer docked
```

---

## 2. 文件清单（Part A-2，共 68 个文件）

> 列 `任务` 表示首个创建它的任务；`F27` 在 T01 建骨架、T05 定稿。

### 2.1 根配置（8）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F01 | `package.json` | 依赖 + 脚本（dev/build/test/typecheck），`type: module` | T01 |
| F02 | `tsconfig.json` | 前端（src + shared）：`jsx: react-jsx`、`paths`（`@/*`→`src/*`，`@shared/*`→`shared/*`）、`strict`、`noEmit` | T01 |
| F03 | `tsconfig.node.json` | server + shared + vite.config + tests：`types: ["node"]`，`moduleResolution: bundler` | T01 |
| F04 | `vite.config.ts` | react 插件、alias、5173 端口、`/api` 代理到 8787、`test` 块 | T01 |
| F05 | `tailwind.config.ts` | content 范围 + token 颜色/圆角/阴影/字体/动效映射（§7.1） | T01 |
| F06 | `postcss.config.js` | `tailwindcss` + `autoprefixer` | T01 |
| F07 | `index.html` | `<div id="root">`、`<body>` 开头的**主题内联脚本**、`<script type="module" src="/src/main.tsx">` | T01 |
| F08 | `.gitignore` | node_modules / dist / .DS_Store / *.log | T01 |

### 2.2 共享契约（2）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F09 | `shared/types.ts` | 全部数据类型 + 响应体 + SSE 事件 map + 错误体（§3.1，唯一真源） | T01 |
| F10 | `shared/constants.ts` | `DEFAULT_SETTINGS`、`LS_SETTINGS_KEY`、字号上下限、`APPROVAL_TIMEOUT_MS=120000`、`SSE_HEARTBEAT_MS=15000`、`SERVER_PORT=8787`、默认标题文案、`SEED_WORKSPACE_ID` | T01 |

### 2.3 样式（4）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F11 | `src/styles/tokens.css` | `:root` 浅色 `--dsw-*` token + 圆角/阴影/动效/尺寸/字体变量（§7.2/§7.3） | T01 |
| F12 | `src/styles/tokens-dark.css` | `body[data-ds-dark-theme]` 深色 token 覆盖 | T01 |
| F13 | `src/styles/base.css` | reset、字体栈、正文/次级字号派生、滚动条皮肤、focus ring、`.ds-menu-surface`/`.ds-shimmer`/`.ds-running-sep`/`.ds-chat-body` 复合类 | T01 |
| F14 | `src/styles/index.css` | 4 个 import + 3 条 `@tailwind` 指令（顺序敏感） | T01 |

### 2.4 后端（11）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F15 | `server/index.ts` | 建 app、`listen(8787)`、端口冲突报错、SIGINT 清理 | T02 |
| F16 | `server/app.ts` | `createApp()` 工厂：`express.json()`、挂 4 个路由、`/api/health`、404 兜底、统一错误中间件 | T02 |
| F17 | `server/errors.ts` | `ApiError(status, code, message)`、`errorHandler`（输出 `{error:{code,message}}`）、`asyncRoute` 包装 | T02 |
| F18 | `server/store.ts` | 内存 `Store`：seed(user/workspaces/models/settings)、session/node/turn CRUD、`nextId`、查询排序 | T02 |
| F19 | `server/sse.ts` | `SseHub`：订阅（含 `from` 回放）、`emit`（入帧缓冲 + 广播）、心跳 15s、连接清理、turn 结束收尾 | T02 |
| F20 | `server/turnRunner.ts` | `TurnRunner`：`start/stop/resolveApproval`、`TurnContext` 实现、停止/超时/异常 → `turn.end` | T02 |
| F21 | `server/scripts.ts` | 4 个剧本 + `streamText` 分块器 + 剧本选择（`index % 4`，`/error` 与 `mock-error` 判定） | T02 |
| F22 | `server/routes/bootstrap.ts` | `GET /api/bootstrap`、`GET/PUT /api/settings` | T02 |
| F23 | `server/routes/sessions.ts` | `GET /api/sessions`、`POST /api/sessions`、`GET /api/sessions/:id`、`PATCH`、`DELETE`、`POST /api/sessions/:id/messages` | T02 |
| F24 | `server/routes/turns.ts` | `GET /api/sessions/:id/events`（SSE 订阅）、`POST /api/turns/:turnId/stop`、`POST /api/turns/:turnId/approvals/:approvalId` | T02 |
| F25 | `server/routes/settings.ts` | 设置读写 + 校验（theme 枚举、fontSize 10–22、modelId 存在） | T02 |

### 2.5 前端核心（13）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F26 | `src/main.tsx` | `createRoot`、导入 `styles/index.css`、渲染 `<App/>` | T01 |
| F27 | `src/App.tsx` | T01：占位骨架（挂载 + 基础容器）；**T05 定稿**：`useBootstrap` + `AppFrame` + `SettingsView/ChatColumn` + 全局错误兜底 | T01→T05 |
| F28 | `src/copy.ts` | 全部中文文案常量（PRD §4.6 + 方案里补充的 `modeLabel` 等），集中可替换 | T03 |
| F29 | `src/api/client.ts` | `ApiError` 类 + `api` 对象（bootstrap/listSessions/createSession/getSession/patchSession/deleteSession/sendMessage/stopTurn/decideApproval/getSettings/putSettings）；统一解析错误体、204 处理 | T03 |
| F30 | `src/api/events.ts` | `openEvents(sessionId, turnId, opts)`：封装 `EventSource`、注册 11 个事件监听、**判别 `error` 事件是否为 MessageEvent**、`onDisconnected/onClosed` 回调 | T03 |
| F31 | `src/state/store.ts` | `useAppStore`（zustand）：数据 + UI 状态 + 全部 actions，`handleServerEvent` 调 `eventReducer` | T03 |
| F32 | `src/hooks/useBootstrap.ts` | 首次挂载拉 bootstrap + sessions，返回 `{ready, error}` | T03 |
| F33 | `src/hooks/useSessionEvents.ts` | `activeTurnId` 存在时订阅 SSE，卸载即关闭；`turn.end` 后清理 | T03 |
| F34 | `src/hooks/useThemeSync.ts` | 把 `settings.theme/contentFontSize` 落到 `body[data-ds-dark-theme]` 与 `html.style.--dsh-content-font-size`，并写 `localStorage` | T03 |
| F35 | `src/hooks/useLayoutTier.ts` | `matchMedia` 判定 `'wide' (≥1024) \| 'rail' (<1024) \| 'mobile' (<768)`，随 resize 更新 | T03 |
| F36 | `src/lib/eventReducer.ts` | **纯函数** `applyEvent(nodes, ev, anchorId)`：11 个事件的节点变更规则（§4.6） | T03 |
| F37 | `src/lib/time.ts` | `formatElapsed(ms) → 'm:ss'`、`formatSidebarTime(iso) → 'HH:mm' / '昨天'`、`formatCountdown(sec)` | T03 |
| F38 | `src/lib/cn.ts` | 极简 `cn(...classes)` 组合器（无依赖） | T03 |

### 2.6 基础 UI 原子（4）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F39 | `src/components/ui/Button.tsx` | `Button`（`primary`/`outline`/`ghost` × `md`/`sm`，几何按 PRD §4.5 按钮规范）+ `IconButton`（28/32/36，可圆可方） | T03 |
| F40 | `src/components/ui/Menu.tsx` | `Menu`：玻璃表面浮层（`.ds-menu-surface`）+ trigger + 右/左对齐 + 外部点击/Esc 关闭 + 键盘无障碍 | T03 |
| F41 | `src/components/icons/Icons.tsx` | 内联 SVG 图标集（`IconProps{size,className}`）：plus / folder / chat / settings / panel-left / chevron-down / send / stop / terminal / file / check / copy / retry / brain / alert / close / search / glob / eye | T03 |
| F42 | `src/components/brand/Brand.tsx` | `FishLogo`（`FISH_LOGO_PATH`，viewBox 23.16×17.04）、`Wordmark`（182×24，含鲸鱼 + HARNESS 徽标，`currentColor`）；文件名内含 MIT 署名注释 | T03 |

### 2.7 布局与侧栏（4）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F43 | `src/components/layout/AppFrame.tsx` | 两列网格（侧栏 + 主列，`minmax(400px,1fr)`）、宽度过渡 0.3s、`tier==='mobile'` 时抽屉（z 71）+ 遮罩（z 70）、预留右栏注释 | T03 |
| F44 | `src/components/sidebar/Sidebar.tsx` | 展开态侧栏（280）：品牌行 60 / 新建会话 38（含 `⌘N` 提示 + 渐隐遮罩）/ `工作区` 分组 / `会话` 分组（空态 `暂无会话`）/ `设置` 行 42 | T03 |
| F45 | `src/components/sidebar/SidebarRail.tsx` | 收起图标轨 56：品牌 logo、新建、会话图标、设置，36×36 圆角 12 | T03 |
| F46 | `src/components/sidebar/SessionRow.tsx` | 会话行（32px，圆角 12，`px-[9px] py-[5px]`，图标 16 + 标题 14/20 截断 + 时间 12/18 tabular），hover/selected 同底 | T03 |

### 2.8 聊天域（10）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F47 | `src/components/chat/ChatColumn.tsx` | 主列：`bg-app`、`container-type: inline-size` + `--chat-w`、装配 Header、Hero 或 Stream、Composer | T04 |
| F48 | `src/components/chat/ChatHeader.tsx` | 标题栏 40px（`10px 28px 0 20px` 内距 + 0.5px 底分隔 + 标题 14/20 截断） | T04 |
| F49 | `src/components/chat/ChatStream.tsx` | 滚动区（`padding 16px 32px`、`overscroll-none`）、按 `node.kind` 分派渲染、尾部附 `RunningStatus` | T04 |
| F50 | `src/components/chat/Hero.tsx` | 空态：垂直居中栈（gap 12）标题行（鲸鱼 24 + `探索未至之境` 26/32 wt500 + `预览版` 徽标）→ 工作区行（28px）→ `Composer variant="hero"` | T04 |
| F51 | `src/components/chat/UserMessage.tsx` | 用户气泡：右对齐、`max-w: min(列宽×0.702, 82%)`、圆角 20、`padding 10px 16px`、14/22、`pre-wrap`、底 `bubble` | T04 |
| F52 | `src/components/chat/AssistantMessage.tsx` | 助手正文（全宽 14/24）：`Markdown` + 操作行（复制/重试，最新常显/历史 hover 显）+ 中断标记（11/18 灰底圆角 8） | T04 |
| F53 | `src/components/chat/Markdown.tsx` | `react-markdown` + `remark-gfm`，自定义 `p/h1–h4/ul/ol/li/a/blockquote/pre/code/table`，代码块带 banner（`markdown-code-block-banner` + 语言名 + 复制） | T04 |
| F54 | `src/components/chat/ProcessRow.tsx` | 折叠行（24px，16px 图标盒 + 6px gap + 13/24 标题，tertiary→hover secondary）：`kind='reasoning'` → `思考`；`kind='tool'` → 工具名 + 运行/完成态着色；展开区（推理正文 13/24 secondary；工具参数/输出走代码块） | T04 |
| F55 | `src/components/chat/RunningStatus.tsx` | 运行态：上方 0.5px 分隔线（`.ds-running-sep`）+ 鲸尾 14px + `深度求索中[，用时 m:ss ···]` 12/22 `deep-diving` + `.ds-shimmer`；`useElapsed` 250ms tick | T04 |
| F56 | `src/components/chat/ErrorRow.tsx` | 错误行：`grid 10px 1fr auto` gap 8、8px 红点、标题 13/20 wt600 `danger`、说明 13/20 `ink-2`、错误码等宽 11/18 | T04 |

### 2.9 审批与输入（4）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F57 | `src/components/approval/ApprovalCard.tsx` | 审批卡：外层 `padding 8px 32px 12px`、卡 `max-width = --chat-w`、1px `warn-secondary` 描边 + 圆角 20 + 底 `input-major` + 阴影 lv2；提示条（`warn-tertiary` 底 / `warn-primary` 字 13/18）；标题 15/24 wt500；命令等宽预览；`拒绝 (Ns)` 倒计时 + `允许`；已处理态中性化 + 按钮禁用 | T04 |
| F58 | `src/components/composer/Composer.tsx` | 输入卡（圆角 28、底 `input-major`、阴影 `.ds-elevation-soft`、`pt-2`、gap 12）：受控 `textarea` 自适应高（docked 36 / hero 52 起，最高 14 行）+ `ComposerToolbar`；Enter 发送 / Shift+Enter 换行 | T04 |
| F59 | `src/components/composer/ComposerToolbar.tsx` | 工具行（`padding 4px 8px 8px`，两侧 gap 12）：左 `+` 圆形按钮（32，底 `selector`）+ 模式 chip（28）；右 模型 chip + 发送按钮（32 圆形 `send` 底，`sending` 旋转弧 800ms，`running` 变停止，禁用 opacity .4） | T04 |
| F60 | `src/components/composer/ModelPicker.tsx` | 模型 chip（28px、`padding 0 4px 0 8px`、13/20 wt500、`max-width 360`）+ `Menu`（右侧下拉，项 34px，选中打勾） | T04 |

### 2.10 设置页（1）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F61 | `src/components/settings/SettingsView.tsx` | 设置视图：40px 头部（`← 返回` + `设置`）+ 分组卡片（`外观`：主题三选 / 正文字号 10–22 滑杆 + 数值 / 模型单选；`通用`：只读信息行：后端地址、版本、数据仅内存提示）；行 42px | T05 |

### 2.11 测试与文档（7）

| ID | 路径 | 职责 | 任务 |
|----|------|------|------|
| F62 | `tests/helpers.ts` | `startServer()`（`createApp().listen(0)` 返回 baseUrl）、`sseCollect(url, {until, maxMs})`（读 ReadableStream 解析 `id/event/data` 帧）、`json(res)` | T05 |
| F63 | `tests/eventReducer.test.ts` | 纯函数测试：4 种剧本事件序列 → 期望节点树；审批 allow/deny；error 事件；重复 delta 追加；anchor 插入位置 | T05 |
| F64 | `tests/api.contract.test.ts` | 13 个端点契约：状态码、响应体形状、错误体（400/404/409）、settings 校验、sessions CRUD、409 `turn_running` | T05 |
| F65 | `tests/sse.replay.test.ts` | 正常订阅收全 11 类事件至 `turn.end`；带 `Last-Event-ID` 只收后续帧；`?from=<cursor>` 回放；审批 allow/deny 分支；stop → `turn.end(stopped)` | T05 |
| F66 | `docs/sequence-diagram.mermaid` | §4 时序图抽取（C1–C6，**已随本架构交付产出**） | 已产出 |
| F67 | `docs/class-diagram.mermaid` | §3 类图抽取（模型 + 后端服务，**已随本架构交付产出**） | 已产出 |
| F68 | `README.md` | 启动/端口/脚本/验收路径（10 步手动 checklist）/ 数据仅内存说明 | T05 |

---

## 3. 数据结构与接口（Part A-3）

### 3.1 `shared/types.ts`（权威，逐行照抄）

```ts
/* ---------- 基础枚举 ---------- */
export type Role = 'user' | 'assistant'
export type NodeKind = 'text' | 'reasoning' | 'tool' | 'approval' | 'error'
export type NodeStatus = 'running' | 'done' | 'error'
export type SessionStatus = 'idle' | 'running'
export type TurnEndStatus = 'done' | 'stopped' | 'error'
export type ThemeMode = 'light' | 'dark' | 'system'
export type ApprovalDecision = 'allow' | 'deny'
export type ApiErrorCode =
  | 'bad_request' | 'not_found' | 'turn_running' | 'approval_closed' | 'internal_error'

/* ---------- 领域模型 ---------- */
export interface User { id: string; name: string; initial: string }
export interface Workspace { id: string; name: string; path: string }
export interface Model { id: string; label: string; provider: string; reasoning: boolean }
export interface Session {
  id: string; title: string; workspaceId: string
  status: SessionStatus; updatedAt: string /* ISO 8601 */
}

export interface ToolInfo { name: string; title: string; argsPreview?: string; output?: string }

export interface ApprovalInfo {
  approvalId: string
  headline: string
  description?: string
  command?: string
  risk: 'normal' | 'warn'
  decision?: ApprovalDecision | null
  expiresAt?: string /* ISO 8601，超时自动 deny（120s） */
}

export interface ErrorInfo { title: string; message: string; code?: string }

export interface ChatNode {
  id: string
  role: Role
  kind: NodeKind
  createdAt: string
  text?: string                       // text / reasoning：流式累计值
  status?: NodeStatus                 // tool / approval
  tool?: ToolInfo
  approval?: ApprovalInfo
  error?: ErrorInfo
}

export interface Settings { theme: ThemeMode; contentFontSize: number; modelId: string }

/* ---------- HTTP 响应体 ---------- */
export interface HealthResponse { ok: true }
export interface BootstrapResponse {
  user: User; workspaces: Workspace[]; models: Model[]
  settings: Settings; activeWorkspaceId: string
}
export interface ActiveTurn { turnId: string; cursor: number }
export interface SessionListResponse { sessions: Session[] }
export interface CreateSessionRequest { workspaceId?: string; title?: string }
export interface CreateSessionResponse { session: Session }
export interface SessionDetailResponse {
  session: Session; nodes: ChatNode[]; activeTurn: ActiveTurn | null
}
export interface PatchSessionRequest { title: string }
export interface PatchSessionResponse { session: Session }
export interface SendMessageRequest { text: string; modelId?: string }
export interface SendMessageResponse { turnId: string; node: ChatNode }
export interface StopTurnResponse { turnId: string }
export interface ApprovalDecisionRequest { decision: ApprovalDecision }
export interface ApprovalDecisionResponse { approvalId: string; decision: ApprovalDecision }
export interface SettingsResponse { settings: Settings }
export interface ApiErrorBody { error: { code: ApiErrorCode; message: string } }

/* ---------- SSE ---------- */
export interface ApprovalPayload {
  approvalId: string; headline: string; description?: string
  command?: string; risk: 'normal' | 'warn'; expiresAt?: string
}

export interface SseEventMap {
  'turn.start':        { turnId: string; assistantNodeId: string }
  'reasoning.start':   { nodeId: string }
  'reasoning.delta':   { nodeId: string; text: string }
  'text.delta':        { nodeId: string; text: string }
  'tool.start':        { nodeId: string; tool: { name: string; title: string; argsPreview?: string } }
  'tool.delta':        { nodeId: string; text: string }
  'tool.end':          { nodeId: string; status: 'done' | 'error'; output?: string }
  'approval.request':  { nodeId: string; approval: ApprovalPayload }
  'approval.resolved': { nodeId: string; approvalId: string; decision: ApprovalDecision }
  'turn.end':          { turnId: string; status: TurnEndStatus; durationMs: number }
  'error':             { code: string; message: string }
}
export type SseEventName = keyof SseEventMap
export interface SseFrame<N extends SseEventName = SseEventName> {
  seq: number; name: N; data: SseEventMap[N]
}
```

> 与 PRD §5.1 的差异：**均为向后兼容的增量**——`SessionDetailResponse` 多 `activeTurn`、`ApprovalPayload` 多可选 `expiresAt`、`BootstrapResponse` 多 `user`。PRD 的 `src/api/types.ts` 由 `shared/types.ts` 取代（不建重复文件）。

### 3.2 模型类图（关系视角）

```mermaid
classDiagram
  direction LR
  class Workspace { +string id; +string name; +string path }
  class Session { +string id; +string title; +string workspaceId; +SessionStatus status; +string updatedAt }
  class ChatNode { +string id; +Role role; +NodeKind kind; +string createdAt; +string text; +NodeStatus status }
  class ToolInfo { +string name; +string title; +string argsPreview; +string output }
  class ApprovalInfo { +string approvalId; +string headline; +string description; +string command; +string risk; +string decision; +string expiresAt }
  class ErrorInfo { +string title; +string message; +string code }
  class Model { +string id; +string label; +string provider; +boolean reasoning }
  class Settings { +ThemeMode theme; +number contentFontSize; +string modelId }
  class User { +string id; +string name; +string initial }
  class TurnRecord { +string turnId; +string sessionId; +number index; +string status; +number cursor; +boolean finished }
  class SseFrame { +number seq; +string name; +object data }

  Workspace "1" --> "0..*" Session : 包含
  Session "1" --> "0..*" ChatNode : nodes 有序
  ChatNode --> ToolInfo : kind=tool
  ChatNode --> ApprovalInfo : kind=approval
  ChatNode --> ErrorInfo : kind=error
  Session --> Model : modelId
  Session "1" --> "0..1" TurnRecord : activeTurn
  TurnRecord "1" --> "0..*" SseFrame : frames 回放缓冲
```

### 3.3 后端类与服务接口（实现蓝图）

```mermaid
classDiagram
  class Store {
    +User user
    +Workspace[] workspaces
    +Model[] models
    +Settings settings
    +string activeWorkspaceId
    +Map sessions
    +Map turns
    +seed() void
    +nextId(prefix) string
    +listSessions(workspaceId) Session[]
    +createSession(workspaceId, title) Session
    +getSession(id) SessionRecord
    +patchSession(id, patch) Session
    +deleteSession(id) boolean
    +appendNode(sessionId, node) ChatNode
    +patchNode(sessionId, nodeId, patch) void
    +createTurn(sessionId, index) TurnRecord
    +getTurn(turnId) TurnRecord
    +setSettings(patch) Settings
  }
  class SseHub {
    +subscribe(req, res, sessionId, turnId, from) void
    +emit(turnId, name, data) void
    +finish(turnId) void
    +activeTurnFor(sessionId) TurnRecord
    -heartbeatTimer
    -clients
  }
  class TurnRunner {
    +start(turn) void
    +stop(turnId) boolean
    +resolveApproval(turnId, approvalId, decision) boolean
    -run(turn) Promise
  }
  class TurnContext {
    +emit(name, data) void
    +sleep(ms) Promise
    +newNode(node) ChatNode
    +patchNode(nodeId, patch) void
    +waitApproval(nodeId, payload) Promise
    +stopped boolean
  }
  class Scripts {
    +pickScript(turn, firstUserText, modelId) number
    +runScript(index, ctx) Promise
    +streamText(ctx, nodeId, text) Promise
  }
  class ApiError {
    +number status
    +string code
    +string message
  }
  TurnRunner --> Store : 读写节点/轮次
  TurnRunner --> SseHub : emit
  TurnRunner --> Scripts : 执行剧本
  Scripts ..> TurnContext : 使用
  TurnContext --> Store
  TurnContext --> SseHub
  SseHub --> Store : 读写 frames
```

**方法与行为约束**

| 方法 | 契约 |
|------|------|
| `Store.createTurn(sessionId,index)` | 生成 `turnId = t_<n>`；`status='pending'`；`frames=[]`；`cursor=0`；`approvalWaiters=new Map()` |
| `SseHub.emit(name,data)` | `seq = ++turn.cursor`；帧入 `turn.frames`；写入所有 `turnId` 匹配的订阅连接；若 `turn.finished` 则写完后 `res.end()` |
| `SseHub.subscribe(...)` | 先写响应头 + `retry: 3000` + 心跳；`from > 0` 时回放 `frames.filter(f => f.seq > from)`；若 `turn.status==='pending'` → 调 `runner.start(turn)`；请求关闭时移除连接并清 timer |
| `TurnRunner.stop(turnId)` | 置 `stopRequested=true`；`sleep` 抛 `StopSignal`；拒绝挂起审批等待（带 StopSignal）；若已结束返回 false |
| `TurnRunner.resolveApproval(...)` | 找到 waiter → resolve(decision)；找不到（已处理/超时）→ 抛 `ApiError(409,'approval_closed')` |
| `TurnRunner.run` | `try { await runScript() } catch (StopSignal) { turn.end(stopped) } catch (e) { emit error; turn.end(error) } finally { session.status='idle'; turn.finished=true; hub.finish() }` |

### 3.4 HTTP 端点（13 个，含状态码）

| # | 方法 路径 | 请求 | 成功响应 | 失败 |
|---|-----------|------|----------|------|
| 1 | `GET /api/bootstrap` | — | `200 BootstrapResponse` | 500 |
| 2 | `GET /api/sessions?workspaceId=` | 省略则用 `activeWorkspaceId` | `200 SessionListResponse`（`updatedAt` 倒序） | 500 |
| 3 | `POST /api/sessions` | `CreateSessionRequest` | `201 CreateSessionResponse`（title 缺省 `新会话`，workspaceId 校验存在） | 400 `bad_request` |
| 4 | `GET /api/sessions/:id` | — | `200 SessionDetailResponse` | 404 `not_found` |
| 5 | `PATCH /api/sessions/:id` | `{title}` 非空 ≤ 200 字 | `200 PatchSessionResponse` | 400 / 404 |
| 6 | `DELETE /api/sessions/:id` | — | `204` 无体 | 404 |
| 7 | `POST /api/sessions/:id/messages` | `SendMessageRequest`（`text` 非空） | `202 SendMessageResponse`（追加 user node；建 turn） | 400 空文本 / 404 / **409 `turn_running`** |
| 8 | `GET /api/sessions/:id/events?turnId=&from=` | 缺 `turnId` → 取该会话 activeTurn | `200 text/event-stream` | 404（session/turn 不存在） |
| 9 | `POST /api/turns/:turnId/stop` | — | `202 StopTurnResponse` | 404 |
| 10 | `POST /api/turns/:turnId/approvals/:approvalId` | `{decision}` | `200 ApprovalDecisionResponse` | 400（非法 decision）/ 404 / 409 `approval_closed` |
| 11 | `GET /api/settings` | — | `200 {settings}` | 500 |
| 12 | `PUT /api/settings` | `Partial<Settings>` | `200 SettingsResponse` | 400 `bad_request`（fontSize 越界 / theme 非枚举 / modelId 不存在） |
| 13 | `GET /api/health` | — | `200 {ok:true}` | — |

**统一错误体**：`{ "error": { "code": "bad_request", "message": "text 不能为空" } }`（`message` 中文、面向用户；`code` 供程序判断）。

### 3.5 SSE 帧格式与事件

```
id: 7
event: text.delta
data: {"nodeId":"n_12","text":"这里"}

```
（帧间空行；`turnId` 不需要重复放在 data 里，订阅即绑定；心跳为注释行 `: ping`，每 15s 一次。）

| event | data | 服务端产生时机 | 前端动作（`eventReducer` 规则） |
|-------|------|----------------|--------------------------------|
| `turn.start` | `{turnId, assistantNodeId}` | 剧本开始 | 在 `nodes` 末尾追加 `{id: assistantNodeId, role:'assistant', kind:'text', text:'', status:'running'}`；记 `anchorId = assistantNodeId` |
| `reasoning.start` | `{nodeId}` | 思考块 | 在 `anchorId` 位置**插入** `{id:nodeId, role:'assistant', kind:'reasoning', text:'', status:'running'}`（`anchorId` 之后保持为锚点） |
| `reasoning.delta` | `{nodeId, text}` | 思考流 | `node.text += text` |
| `text.delta` | `{nodeId, text}` | 正文流 | `node.text += text`；`node.status='running'` |
| `tool.start` | `{nodeId, tool}` | 工具开始 | 在 `anchorId` 位置插入 `{kind:'tool', tool:{...}, status:'running'}` |
| `tool.delta` | `{nodeId, text}` | 工具输出 | `node.tool.output = (node.tool.output ?? '') + text` |
| `tool.end` | `{nodeId, status, output?}` | 工具结束 | `node.status = status`；`output` 有值则覆盖写入 |
| `approval.request` | `{nodeId, approval}` | 需要审批 | 在 `anchorId` 位置插入 `{kind:'approval', approval:{...decision:null}, status:'running'}` |
| `approval.resolved` | `{nodeId, approvalId, decision}` | 审批结果/超时/停止 | `node.approval.decision = decision`；`node.status='done'` |
| `turn.end` | `{turnId, status, durationMs}` | 轮次结束 | 清理运行态（store 侧：`activeTurnId=null`、`runningSince=null`、`session.status='idle'`、`anchorId=null`）；记录 `lastTurnStatus` |
| `error` | `{code, message}` | 剧本错误分支 | 在数组末尾追加 `{kind:'error', role:'assistant', error:{title:'请求出错', message, code}}` |

**回放/重连规则（关键）**

| 场景 | 服务端行为 | 前端行为 |
|------|------------|----------|
| 正常首连 | `from=0`（或无 `from`），从头推流 | 订阅即收全量，无需快照 |
| 断线自动重连 | 读 `Last-Event-ID` 头 → 只回放 `seq > lastEventId` | 什么都不做（`EventSource` 自动重连；`es.onerror` 不改变 UI 状态，仅置 `connecting` 标记，可选） |
| 页面刷新/中途进入 | 客户端先 `GET /api/sessions/:id`，拿 `activeTurn.cursor`，再 `?from=<cursor>` 订阅 | store 用快照覆盖 `nodes`，再以 cursor 续流 |
| 轮次已结束 | 回放完毕即 `res.end()`（不维持长连） | `turn.end` 已处理 → 关闭并清理 |
| 无订阅者的 pending 轮次 | 5s 兜底定时器自动 `start(turn)`（仍缓冲帧） | 不影响（正常路径总是先订阅） |

**`error` 事件名的陷阱（必守）**：`EventSource` 的 `error` 同时承载「服务端 `event: error` 帧」与「网络错误」。`src/api/events.ts` 中必须：

```ts
es.addEventListener('error', (ev) => {
  if (ev instanceof MessageEvent && typeof ev.data === 'string') {
    const data = JSON.parse(ev.data) as SseEventMap['error']
    handlers['error']?.(data)          // 服务端错误事件
  } else {
    onDisconnected?.()                 // 网络/连接错误，交给自动重连
  }
})
```
并在 `es.onerror` 里不抛错、不改业务状态。其余 10 个事件用 `addEventListener(name, e => handlers[name](JSON.parse(e.data)))`。

### 3.6 前端 store 形状（`src/state/store.ts`）

```ts
export type ViewMode = 'chat' | 'settings'
export type LayoutTier = 'wide' | 'rail' | 'mobile'

interface AppState {
  /* ---- 服务端数据 ---- */
  ready: boolean
  bootError: string | null
  user: User | null
  workspaces: Workspace[]
  models: Model[]
  settings: Settings
  activeWorkspaceId: string
  sessions: Session[]
  activeSessionId: string | null
  nodes: Record<string, ChatNode[]>          // sessionId → 有序节点
  lastTurnStatus: Record<string, TurnEndStatus>

  /* ---- 轮次运行态 ---- */
  activeTurnId: string | null
  assistantAnchorId: string | null           // turn.start 的 assistantNodeId
  runningSince: number | null                // ms 时间戳，驱动计时
  sending: boolean                           // POST /messages 在途
  deciding: Record<string, boolean>          // approvalId → 审批请求在途

  /* ---- UI ---- */
  view: ViewMode
  sidebarCollapsed: boolean                  // 用户手动收轨（tier!=='mobile' 时生效）
  sidebarWidth: number                       // 固定 280（拖拽为 P2）
  drawerOpen: boolean                        // tier==='mobile' 的抽屉

  /* ---- actions ---- */
  bootstrap(): Promise<void>
  refreshSessions(): Promise<void>
  selectSession(id: string): Promise<void>
  createSession(): Promise<void>
  deleteSession(id: string): Promise<void>
  renameSession(id: string, title: string): Promise<void>
  sendMessage(text: string): Promise<void>
  stopTurn(): Promise<void>
  decideApproval(nodeId: string, approvalId: string, decision: ApprovalDecision): Promise<void>
  patchSettings(patch: Partial<Settings>): Promise<void>
  setActiveWorkspace(id: string): Promise<void>
  setView(v: ViewMode): void
  toggleSidebar(): void
  setDrawerOpen(open: boolean): void
  handleServerEvent(name: SseEventName, data: unknown): void
}
```

**不变式（可写进测试）**
- `nodes[sid]` 是纯数组顺序渲染源，节点只追加/原地更新，**从不重排已存在节点**（插入仅发生在锚点处）。
- `activeTurnId !== null` ⟺ 当前会话存在运行中轮次 ⟺ 输入卡显示「停止生成」。
- `sendMessage` 期间 `sending=true` 禁止重复提交；服务端 409 `turn_running` 时把错误以行内提示（`bootError` 之外的 `sessionError` 字段可省，直接 `console.warn` + 保持禁用）处理，不弹窗。

### 3.7 组件 Props 表

| 组件 | Props | 备注 |
|------|-------|------|
| `AppFrame` | `{ children: ReactNode }` | 内部读 `tier`/`sidebarCollapsed`/`drawerOpen` |
| `Sidebar` | `{}` | 读 store |
| `SidebarRail` | `{}` | 读 store |
| `SessionRow` | `{ session: Session; active: boolean; onSelect(id): void; onDelete(id): void }` | 删除按钮 hover 可见（`×`），点击需 `stopPropagation` |
| `Button` | `{ variant: 'primary'\|'outline'\|'ghost'; size: 'md'\|'sm'; disabled?; onClick?; children; className? }` | md: h-36/rounded-md/px-14/14-22；sm: h-28/rounded-sm/px-3/13-20 |
| `IconButton` | `{ size?: 28\|32\|36; shape?: 'circle'\|'square'; label: string; active?: boolean; disabled?; onClick?; children }` | `label` 用于 `aria-label`/`title` |
| `Menu` | `{ trigger: ReactNode; align?: 'left'\|'right'; minWidth?: number; maxWidth?: number; children: (close: () => void) => ReactNode }` | 内部管开合；浮层用 `.ds-menu-surface` |
| `FishLogo` | `{ size?: number; className?: string }` | 高度按 23.16:17.04 保持比例 |
| `Wordmark` | `{ size?: number; className?: string }` | 默认 size=24 → 宽 182 |
| `Icon`（集） | `{ size?: number; className?: string }` | 默认 16 |
| `ChatColumn` | `{}` | 读 store；决定 Hero vs 流 |
| `ChatHeader` | `{ title: string }` | 40px 高 |
| `ChatStream` | `{ nodes: ChatNode[]; running: boolean; runningSince: number \| null; turnStatus?: TurnEndStatus; onDecide(nodeId, approvalId, decision): void }` | props 注入便于单测 |
| `Hero` | `{ workspace: Workspace \| null; onPickWorkspace(): void }` | 内含 `Composer variant="hero"` |
| `UserMessage` | `{ node: ChatNode }` | — |
| `AssistantMessage` | `{ node: ChatNode; isLast: boolean; interrupted: boolean }` | hover 显示操作行；`interrupted` → 中断标记 |
| `Markdown` | `{ text: string }` | 无状态 |
| `ProcessRow` | `{ node: ChatNode }` | `kind` 决定 reasoning/tool 分支；本地 `expanded` 状态 |
| `RunningStatus` | `{ since: number }` | 内部 250ms tick |
| `ErrorRow` | `{ error: ErrorInfo }` | — |
| `ApprovalCard` | `{ node: ChatNode; pending: boolean; onDecide(decision): void }` | 本地倒计时（`expiresAt` 或 120s 常量） |
| `Composer` | `{ variant: 'hero'\|'docked' }` | 读 store（`activeSessionId` 可为 null → 发送时先建会话） |
| `ComposerToolbar` | `{ variant; models: Model[]; modelId: string; onModelChange(id): void; canSend: boolean; sending: boolean; running: boolean; onSend(): void; onStop(): void }` | 纯展示 + 回调 |
| `ModelPicker` | `{ models: Model[]; value: string; onChange(id): void; disabled?: boolean }` | 用 `Menu` |
| `SettingsView` | `{}` | 读/写 store | 

---

## 4. 程序调用流程（Part A-4）

### 4.1 首屏 bootstrap（C1）

```mermaid
sequenceDiagram
  autonumber
  participant B as 浏览器
  participant H as index.html 内联脚本
  participant R as React(App)
  participant ST as store(zustand)
  participant API as api/client
  participant N as Express :8787

  B->>H: 解析 body 首个 script（同步执行）
  H->>H: 读 localStorage["dsh.settings.v1"]，解析失败则忽略
  H->>H: 若 theme=dark 或 (system 且 prefers-color-scheme: dark) 则 document.body.dataset.dsDarkTheme = ""
  H->>H: document.documentElement.style.setProperty("--dsh-content-font-size", size+"px")
  Note over H: 首帧即正确主题/字号，避免闪白
  B->>R: main.tsx 渲染 App
  R->>ST: bootstrap()（useBootstrap 内触发）
  ST->>API: api.bootstrap()
  API->>N: GET /api/bootstrap
  N-->>API: 200 {user, workspaces, models, settings, activeWorkspaceId}
  API-->>ST: BootstrapResponse
  ST->>ST: 写入 user/workspaces/models/settings/activeWorkspaceId
  ST->>API: api.listSessions(activeWorkspaceId)
  API->>N: GET /api/sessions?workspaceId=ws_default
  N-->>API: 200 {sessions: [...]}
  API-->>ST: SessionListResponse
  ST->>ST: ready = true（bootError 为 null）
  R->>R: 渲染 AppFrame + Sidebar +（无 activeSession → Hero）
  Note over R,N: 场景 A：用户无会话且无切换意图 → 只读，无写请求
  Note over R,N: 场景 B：用户主动切换主题 → patchSettings → PUT /api/settings（见 C5）
```

`useBootstrap` 若能选中会话（`sessions[0]`）则**不自动选中**（保持空态 Hero，满足 G1 截图）；仅当 URL hash 为 `#s=<id>` 时自动打开（便于 QA 直达，可选实现）。

### 4.2 新建 / 切换会话（C2）

```mermaid
sequenceDiagram
  autonumber
  participant U as 用户
  participant SB as Sidebar
  participant ST as store
  participant API as api/client
  participant N as Express

  U->>SB: 点击「新建会话」(⌘N)
  SB->>ST: createSession()
  ST->>API: api.createSession({ workspaceId: activeWorkspaceId })
  API->>N: POST /api/sessions
  N->>N: 校验 workspace 存在，生成 s_<n>，title="新会话"，status=idle，updatedAt=now
  N-->>API: 201 {session}
  API-->>ST: session
  ST->>ST: sessions.unshift(session)；activeSessionId=session.id；nodes[id]=[]；view='chat'
  U->>SB: 点击某会话行
  SB->>ST: selectSession(id)
  ST->>API: api.getSession(id)
  API->>N: GET /api/sessions/:id
  N-->>API: 200 {session, nodes, activeTurn}
  API-->>ST: 快照
  ST->>ST: nodes[id]=nodes；若 activeTurn≠null → activeTurnId=turnId, runningSince=Date.now(), from=activeTurn.cursor
  ST-->>ST: useSessionEvents 侦测 activeTurnId → 订阅 SSE（?from=cursor）
  U->>SB: 删除会话（hover 的 ×）
  SB->>ST: deleteSession(id)
  ST->>API: api.deleteSession(id) → N: DELETE /api/sessions/:id → 204
  ST->>ST: 移出 sessions；若为当前会话 → activeSessionId=null（回 Hero）
```

### 4.3 发送消息 → SSE 流 → 渲染（C3，主链路）

```mermaid
sequenceDiagram
  autonumber
  participant U as 用户
  participant CP as Composer
  participant ST as store
  participant API as api/client
  participant N as Express
  participant TR as TurnRunner
  participant HUB as SseHub
  participant SC as scripts

  U->>CP: 输入文本 + Enter（Shift+Enter 换行）
  CP->>ST: sendMessage(text)
  ST->>ST: sending = true
  ST->>API: api.sendMessage(sessionId ?? (await createSession()), {text, modelId: settings.modelId})
  API->>N: POST /api/sessions/:id/messages
  N->>N: text 空 → 400；session.status==='running' → 409 turn_running
  N->>N: store.appendNode(user) ；store.createTurn(index=session.turnCount++) ；session.status='running'
  N-->>API: 202 {turnId, node(user)}
  API-->>ST: {turnId, node}
  ST->>ST: nodes[id] 追加 user 节点；activeTurnId=turnId；runningSince=Date.now()；sending=false
  ST->>API: openEvents(sessionId, turnId, {from: 0})
  API->>N: GET /api/sessions/:id/events?turnId=t_1&from=0（EventSource）
  N->>HUB: subscribe(res, sessionId, turnId, from=0)
  HUB-->>API: 200 text/event-stream，立即写 retry + `: ping`
  HUB->>TR: turn.status==='pending' → start(turn)
  TR->>SC: runScript(index % 4, ctx)
  loop 每 30–50ms 一块（2–6 字）
    SC->>TR: ctx.emit('text.delta', {nodeId, text})
    TR->>HUB: emit → seq++
    HUB-->>API: id/event/data 帧
    API-->>ST: handleServerEvent('text.delta', data)
    ST->>ST: applyEvent(nodes, ev, anchorId)
    ST-->>CP: 订阅式重渲染（正文逐字追加；发送按钮 → 停止生成）
  end
  SC->>TR: ctx.emit('turn.end', {status:'done', durationMs})
  TR->>HUB: emit（帧入缓冲）
  HUB-->>API: 帧
  HUB->>HUB: finish(turn)：写完即 res.end()
  API-->>ST: handleServerEvent('turn.end')
  ST->>ST: activeTurnId=null；runningSince=null；anchorId=null；lastTurnStatus[sid]='done'；session.status='idle'
  API->>API: es.close()
```

**剧本 4 段内容（供工程师直接写入 `scripts.ts`）**

| `index%4` | 剧本 | 事件序列 |
|-----------|------|----------|
| 0 | 文本回复 | `turn.start` → `text.delta`×N（Markdown：`## 方案要点` + 段落 + 代码块 + 列表）→ `turn.end(done)` |
| 1 | 思考 + 回复 | `turn.start` → `reasoning.start` → `reasoning.delta`×N（2–3 句）→ `text.delta`×N → `turn.end(done)` |
| 2 | 工具调用 | `turn.start` → `tool.start(read_file)` → `tool.delta`×N → `tool.end(done)` → `text.delta`×N → `turn.end(done)` |
| 3 | 需审批 | `turn.start` → `tool.start(run_command, "rm -rf ./tmp/cache")` → `approval.request` → 等待（C4）→ allow：`tool.end(done)` + `text.delta` + `turn.end(done)`；deny：`tool.end(error)` + `text.delta("已跳过该命令")` + `turn.end(done)` |

### 4.4 审批分支（C4）

```mermaid
sequenceDiagram
  autonumber
  participant U as 用户
  participant AC as ApprovalCard
  participant ST as store
  participant API as api/client
  participant N as Express
  participant TR as TurnRunner
  participant HUB as SseHub
  participant SC as scripts

  SC->>TR: ctx.emit('tool.start', {nodeId: tn, tool: {name:'run_command', title:'执行命令', argsPreview:'rm -rf ./tmp/cache'}})
  SC->>TR: ctx.emit('approval.request', {nodeId: an, approval:{approvalId, headline:'需要执行命令', description, command, risk:'warn', expiresAt}})
  TR->>HUB: emit（广播）
  HUB-->>ST: 两帧 → 插入工具行（running）+ 审批卡（按钮可用，开始倒计时）
  SC->>TR: await ctx.waitApproval(an, payload)  （挂起，写 turn.approvalWaiters）
  TR->>TR: 启动 120s 定时器（到点 resolve('deny')）

  alt 用户点「允许」
    U->>AC: 点击 允许
    AC->>ST: decideApproval(an, approvalId, 'allow')
    ST->>ST: deciding[approvalId]=true（按钮禁用 + 文案「处理中」）
    ST->>API: api.decideApproval(turnId, approvalId, 'allow')
    API->>N: POST /api/turns/:turnId/approvals/:approvalId {decision:'allow'}
    N->>TR: resolveApproval(...)
    TR->>SC: waiter.resolve('allow')
    N-->>API: 200 {approvalId, decision}
    API-->>ST: deciding=false
    SC->>TR: ctx.patchNode(tn,{status:'done'})，然后 ctx.emit('tool.end',{nodeId:tn,status:'done',output})
    SC->>TR: ctx.emit('approval.resolved',{nodeId:an,approvalId,decision:'allow'})
    SC->>TR: ctx.emit('text.delta', ... 总结)，然后 ctx.emit('turn.end',{status:'done'})
    TR->>HUB: 广播
    HUB-->>ST: 卡片转已处理（提示条中性化/按钮禁用）、工具行转绿、正文流出
  else 用户点「拒绝」
    U->>AC: 点击 拒绝（倒计时文案）
    AC->>ST: decideApproval(an, approvalId, 'deny')
    ST->>API: POST ... {decision:'deny'} → TR.resolveApproval → waiter.resolve('deny')
    SC->>TR: ctx.emit('tool.end',{nodeId:tn,status:'error'})，然后 ctx.emit('approval.resolved',{decision:'deny'})
    SC->>TR: ctx.emit('text.delta', {text:'已跳过该命令'})，然后 ctx.emit('turn.end',{status:'done'})
  else 120s 超时
    TR->>SC: waiter.resolve('deny')（与拒绝同分支）
    Note over TR: 超时后 POST 该 approvalId → 409 approval_closed
  else 重复点击 / 已处理
    AC->>ST: 按钮已 disabled，不再发起
    N-->>API: 409 {error:{code:'approval_closed'}}
  end
```

### 4.5 停止生成（C5）

```mermaid
sequenceDiagram
  autonumber
  participant U as 用户
  participant SB as SendButton(停止态)
  participant ST as store
  participant API as api/client
  participant N as Express
  participant TR as TurnRunner
  participant HUB as SseHub

  U->>SB: 点击 ⏹（running=true 时显示）
  SB->>ST: stopTurn()
  ST->>API: api.stopTurn(activeTurnId)
  API->>N: POST /api/turns/:turnId/stop
  N->>TR: stop(turnId) → turn.stopRequested = true
  N-->>API: 202 {turnId}
  TR->>TR: 脚本内 ctx.sleep 抛 StopSignal（或拒绝挂起审批 waiter）
  TR->>HUB: emit('turn.end', {status:'stopped', durationMs})
  HUB-->>ST: 帧
  ST->>ST: 清运行态；lastTurnStatus[sid]='stopped'；session.status='idle'
  ST-->>SB: 按钮回到 发送 状态
  ST-->>U: 尾部出现 11/18 灰底「已中断」标记
  HUB->>HUB: finish(turn) → res.end()
```

### 4.6 主题 / 字号切换（C6）

```mermaid
sequenceDiagram
  autonumber
  participant U as 用户
  participant SV as SettingsView
  participant ST as store
  participant TS as useThemeSync
  participant API as api/client
  participant N as Express

  U->>SV: 选择 深色 / 拖动字号滑杆(10–22)
  SV->>ST: patchSettings({theme:'dark'}) 或 {contentFontSize:16}
  ST->>ST: 乐观更新 settings（UI 立即生效）
  ST->>API: api.putSettings(patch)
  API->>N: PUT /api/settings（服务端校验 400 时抛出）
  N-->>API: 200 {settings}
  API-->>ST: 以服务端结果覆盖 settings
  ST->>TS: settings 变化（订阅）
  TS->>TS: body.dataset.dsDarkTheme 增删；html.style["--dsh-content-font-size"]=size+"px"
  TS->>TS: localStorage["dsh.settings.v1"] = JSON.stringify(settings)
  Note over TS: 组件零改动：仅 token 值切换（P1-1/P1-2）
  alt 服务端返回 400
    ST->>ST: 回滚 settings 到请求前的值，SV 行内显示错误文案
  end
```

### 4.7 `applyEvent` 伪码（`src/lib/eventReducer.ts`，逐条可测）

```ts
export function applyEvent(nodes: ChatNode[], ev: SseFrame, anchorId: string | null): ChatNode[] {
  const out = nodes.slice()
  const at = anchorId ? Math.max(out.findIndex(n => n.id === anchorId), 0) : out.length
  const idx = (id: string) => out.findIndex(n => n.id === id)
  switch (ev.name) {
    case 'turn.start':
      out.push({ id: ev.data.assistantNodeId, role: 'assistant', kind: 'text',
                 text: '', status: 'running', createdAt: nowIso() }); break
    case 'reasoning.start':
      out.splice(at, 0, { id: ev.data.nodeId, role: 'assistant', kind: 'reasoning',
                          text: '', status: 'running', createdAt: nowIso() }); break
    case 'tool.start':
      out.splice(at, 0, { id: ev.data.nodeId, role: 'assistant', kind: 'tool',
                          tool: { ...ev.data.tool }, status: 'running', createdAt: nowIso() }); break
    case 'approval.request':
      out.splice(at, 0, { id: ev.data.nodeId, role: 'assistant', kind: 'approval',
                          approval: { ...ev.data.approval, decision: null },
                          status: 'running', createdAt: nowIso() }); break
    case 'reasoning.delta': case 'text.delta': {
      const i = idx(ev.data.nodeId); if (i < 0) break
      out[i] = { ...out[i], text: (out[i].text ?? '') + ev.data.text, status: 'running' }; break }
    case 'tool.delta': {
      const i = idx(ev.data.nodeId); if (i < 0) break
      const t = out[i].tool!
      out[i] = { ...out[i], tool: { ...t, output: (t.output ?? '') + ev.data.text } }; break }
    case 'tool.end': {
      const i = idx(ev.data.nodeId); if (i < 0) break
      out[i] = { ...out[i], status: ev.data.status,
                 tool: { ...out[i].tool!, output: ev.data.output ?? out[i].tool!.output } }; break }
    case 'approval.resolved': {
      const i = idx(ev.data.nodeId); if (i < 0) break
      out[i] = { ...out[i], status: 'done',
                 approval: { ...out[i].approval!, decision: ev.data.decision } }; break }
    case 'error':
      out.push({ id: `err_${Date.now()}`, role: 'assistant', kind: 'error', createdAt: nowIso(),
                 error: { title: '请求出错', message: ev.data.message, code: ev.data.code } }); break
    case 'turn.end':
      out.forEach((n, i) => { if (n.status === 'running') out[i] = { ...n, status: 'done' } }); break
  }
  return out
}
```
（`turn.end` 的清理（`activeTurnId`/`runningSince`/`anchorId`/`session.status`）在 store 的 `handleServerEvent` 里做，不属于节点数组变换。）

---

## 5. 任务列表（Part B，5 个任务，按依赖顺序）

> 任务 1 必须是"项目基础设施"；每个任务 ≥3 个文件；后续任务尽量只依赖 T01（或前一项）。

### T01 · 项目基础设施与主题底座（P0）

| 项 | 内容 |
|----|------|
| 依赖 | 无 |
| 文件 | F01 `package.json` · F02 `tsconfig.json` · F03 `tsconfig.node.json` · F04 `vite.config.ts` · F05 `tailwind.config.ts` · F06 `postcss.config.js` · F07 `index.html` · F08 `.gitignore` · F09 `shared/types.ts` · F10 `shared/constants.ts` · F11 `src/styles/tokens.css` · F12 `src/styles/tokens-dark.css` · F13 `src/styles/base.css` · F14 `src/styles/index.css` · F26 `src/main.tsx` · F27 `src/App.tsx`（占位骨架） |
| 实现要点 | ① 按 §6 装依赖；② `shared/types.ts` **逐字照 §3.1**；③ `tokens.css` / `tokens-dark.css` 按 §7.2 表落地（浅色在 `:root`、深色在 `body[data-ds-dark-theme]`）；④ `tailwind.config.ts` 按 §7.1 映射表；⑤ `index.html` 的 `<body>` 首个 `<script>` 做主题/字号预置（§4.1 步骤 2–4）；⑥ `App.tsx` 仅渲染占位文本（"DSH UI clone · bootstrapping…"），保证 `npm run dev` 能开屏 |
| 验收点 | `npm run dev` 起 5173 + 8787 不报错（8787 可 404，T02 才实现）；页面背景 = `--dsw-alias-bg-base`；`document.body.dataset.dsDarkTheme` 可手动切换并整页变色；`npm run typecheck` 通过；`grep -rn "#[0-9a-fA-F]\{3,6\}" src/components` 无结果（此时 components 尚未建，仅确认约定） |

### T02 · 后端最小可用逻辑 + 共享契约实现（P0）

| 项 | 内容 |
|----|------|
| 依赖 | T01 |
| 文件 | F15–F25（11 个：`server/index.ts` · `app.ts` · `errors.ts` · `store.ts` · `sse.ts` · `turnRunner.ts` · `scripts.ts` · `routes/bootstrap.ts` · `sessions.ts` · `turns.ts` · `settings.ts`） |
| 实现要点 | ① §3.4 的 13 个端点 + 统一错误体 + 5 个错误码；② `Store` 内存结构按 §3.3；③ SSE：`id/event/data` 帧、15s `: ping`、`from`/`Last-Event-ID` 回放、`res.flushHeaders()`、结束即 `res.end()`；④ pending 轮次由首个订阅者启动（+5s 兜底）；⑤ §4.3 四种剧本 + 分块节奏 30–50ms/2–6 字；⑥ 审批 120s 超时自动 deny；⑦ 停止 → `turn.end(stopped)`；⑧ `session.status` 与 `updatedAt`、标题自动取名规则 |
| 验收点 | `curl` 走通：health / bootstrap / 建会话 / 发消息（202）/ SSE 收 ≥3 类事件至 `turn.end` / 停止（stopped）/ 审批 allow 与 deny 两分支 / 重复发送 409 `turn_running` / 空 text 400 / 不存在会话 404 / PUT settings 越界 400；`npm run typecheck`（`tsconfig.node.json`）通过 |

### T03 · 前端数据层 + 布局骨架 + 基础原子（P0/P1）

| 项 | 内容 |
|----|------|
| 依赖 | T01、T02 |
| 文件 | F28–F46（19 个）：`copy.ts` · `api/client.ts` · `api/events.ts` · `state/store.ts` · `hooks/{useBootstrap,useSessionEvents,useThemeSync,useLayoutTier}.ts` · `lib/{eventReducer,time,cn}.ts` · `ui/{Button,Menu}.tsx` · `icons/Icons.tsx` · `brand/Brand.tsx` · `layout/AppFrame.tsx` · `sidebar/{Sidebar,SidebarRail,SessionRow}.tsx` |
| 实现要点 | ① `client.ts` 统一错误体解析 + `ApiError`；② `events.ts` 注册 11 个监听 + `error` 事件 `MessageEvent` 判别（§3.5 陷阱）；③ `store.ts` 按 §3.6 形状与不变式，`handleServerEvent` 调 `applyEvent`（§4.7 伪码）；④ `AppFrame` 两列网格 + 三档响应式（≥1024 展开 / <1024 收轨 56 / <768 抽屉 + 遮罩 z70/71）；⑤ Sidebar 几何按 PRD §4.4（60/38/36/32/42）；⑥ 图标全内联 SVG；⑦ 品牌 path 从 `/tmp/_dsh_src/packages/client/ui-primitives/src/client/{FishLogo,BrandWordmark}.tsx` 复制并保留署名注释 |
| 验收点 | 侧栏展开 280±1px、<1024 变 56px 轨、<768 出抽屉且主列被遮罩拦截；点侧栏行 → `GET /api/sessions/:id` 发出、`activeSessionId` 变化；新建会话 201 后列表新增；`useThemeSync` 切 `data-ds-dark-theme` 且写 localStorage；**所有颜色来自 token 类**（无裸色值）；`store` 无 `any` |

### T04 · 聊天域：Hero / 流 / 运行态 / 审批 / 输入卡（P0/P1）

| 项 | 内容 |
|----|------|
| 依赖 | T03（复用 store、Button、Menu、icons、brand、copy） |
| 文件 | F47–F60（14 个）：`chat/{ChatColumn,ChatHeader,ChatStream,Hero,UserMessage,AssistantMessage,Markdown,ProcessRow,RunningStatus,ErrorRow}.tsx` · `approval/ApprovalCard.tsx` · `composer/{Composer,ComposerToolbar,ModelPicker}.tsx` |
| 实现要点 | ① `--chat-w` 容器查询（§1.2 D18）+ 滚动区 padding 16/32；② 用户气泡/助手正文/过程行/间距规则严格按 PRD §4.4（4/12/16px）；③ `ProcessRow` 折叠 + 展开（推理正文 13/24 secondary；工具输出代码块），运行图标旋转、完成转 success 绿；④ `RunningStatus` 分隔线 + shimmer + `m:ss` 计时（<1s 只显示 `深度求索中`）；⑤ `ApprovalCard` 倒计时 `拒绝 (Ns)`、`允许` primary、`处理中` pending、已处理中性化；⑥ `Composer` 圆角 28 + `.ds-elevation-soft`、docked 36 / hero 52 起步、最高 14 行、Enter 发送；⑦ `SendButton` 四态（send/sending 旋转/stop/disabled opacity .4）；⑧ Markdown 代码块带 banner |
| 验收点 | 无会话 → Hero（鲸鱼 + `探索未至之境` + `预览版` 徽标 + 工作区行 + 输入卡）；发送后气泡右对齐、正文逐字流出、尾部出现运行态与计时；4 种剧本依次触发文本/思考/工具/审批/错误全部视觉状态；审批 allow 与 deny 两分支与超时；停止生成出现「已中断」标记；模型菜单玻璃浮层；发送按钮 32 圆 #418CE6（浅）/ #7AAAFF（深） |

### T05 · 设置页 + 视图装配 + 测试与文档（P1/交付）

| 项 | 内容 |
|----|------|
| 依赖 | T03、T04 |
| 文件 | F27（`App.tsx` 定稿）· F61 `settings/SettingsView.tsx` · F62–F65 `tests/{helpers,eventReducer.test,api.contract.test,sse.replay.test}.ts` · F68 `README.md` |
| 实现要点 | ① `SettingsView`：40px 头部 + `外观` 分组卡（主题三选 / 字号滑杆 10–22 + 数值 / 模型单选）+ `通用` 只读信息行；行 42px、圆角 12；② `App.tsx`：`useBootstrap` → 未 ready 显示轻量骨架、`bootError` 显示可重试错误；`view==='settings'` 切主区视图；③ 测试按 F62–F65 四个文件实现（`helpers` 用 `createApp().listen(0)` + 全局 `fetch`，SSE 读流解析帧；不引 jsdom/supertest）；④ `README.md`：启动、端口、脚本、10 步手动验收清单 |
| 验收点 | 设置页可改主题/字号/模型并即时生效、刷新后保持（服务端 + localStorage）；`npm test` 全绿（4 个测试文件：helpers + 3 个 `*.test.ts`，覆盖 13 端点 + 回放 + reducer）；`npm run typecheck` 通过；`npm run build` 产出 `dist/`；README 清单可照做 |

**任务依赖图**

```mermaid
graph LR
  T01["T01 基础设施与主题底座"] --> T02["T02 后端最小逻辑"]
  T01 --> T03["T03 数据层+布局骨架+原子"]
  T02 --> T03
  T03 --> T04["T04 聊天域"]
  T03 --> T05["T05 设置页+装配+测试"]
  T04 --> T05
```

---

## 6. 依赖包清单（Part B-6）

### 6.1 运行依赖（`dependencies`）

| 包 | 版本 | 用途 |
|----|------|------|
| `react` | `^18.3.1` | UI 框架 |
| `react-dom` | `^18.3.1` | DOM 渲染 |
| `express` | `^4.21.2` | 后端 REST + SSE（4.x 与 `@types/express@4` 匹配） |
| `zustand` | `^4.5.5` | 单 store 状态管理（流式高频更新友好） |
| `react-markdown` | `^9.0.1` | 助手正文 Markdown → React（ESM-only，Vite 直接可用） |
| `remark-gfm` | `^4.0.0` | 表格/删除线/自动链接 |

### 6.2 开发依赖（`devDependencies`）

| 包 | 版本 | 用途 |
|----|------|------|
| `vite` | `^5.4.11` | dev server + 构建 |
| `@vitejs/plugin-react` | `^4.3.4` | React 插件（HMR） |
| `typescript` | `^5.6.3` | 类型检查 |
| `tailwindcss` | `^3.4.17` | 原子类（**v3**，配置方式见 §7.1） |
| `postcss` | `^8.4.49` | Tailwind 依赖 |
| `autoprefixer` | `^10.4.20` | 前缀 |
| `tsx` | `^4.19.2` | 直接运行/热重启 `server/*.ts` |
| `concurrently` | `^9.1.0` | `npm run dev` 同时起前后端 |
| `vitest` | `^2.1.8` | 单元/契约测试（node 环境） |
| `@types/node` | `^22.10.1` | Node 类型 |
| `@types/react` | `^18.3.12` | React 类型 |
| `@types/react-dom` | `^18.3.1` | React DOM 类型 |
| `@types/express` | `^4.17.21` | Express 类型 |

**明确不引入**：MUI / shadcn / clsx / lucide-react / axios / socket.io / react-router / uuid（ID 自增用 `store.nextId`）/ dayjs（`src/lib/time.ts` 手写）/ jsdom / supertest。

---

## 7. 共享知识 / 跨文件约定（Part B-8）

### 7.1 Tailwind ↔ Token 映射（`tailwind.config.ts`，实现须逐条一致）

```js
theme: {
  extend: {
    colors: {
      app: 'var(--dsw-alias-bg-base)',
      sidebar: 'var(--dsw-specific-sidebar-fill)',
      bubble: 'var(--dsw-specific-bubble)',
      'input-major': 'var(--dsw-specific-input-major)',
      selector: 'var(--dsw-specific-selector)',
      'layer-1': 'var(--dsw-alias-bg-layer-1)',
      'layer-2': 'var(--dsw-alias-bg-layer-2)',
      'layer-3': 'var(--dsw-alias-bg-layer-3)',
      mask: 'var(--dsw-alias-bg-mask-1)',
      ink: {
        DEFAULT: 'var(--dsw-alias-label-primary)',
        2: 'var(--dsw-alias-label-secondary)',
        3: 'var(--dsw-alias-label-tertiary)',
        4: 'var(--dsw-alias-label-caption)',
        on: 'var(--dsw-alias-label-on-color)',
        bluish: 'var(--dsw-alias-label-primary-bluish)',
        diving: 'var(--dsw-alias-label-deep-diving)',
      },
      line: { 1: 'var(--dsw-alias-border-l1)', 2: 'var(--dsw-alias-border-l2)',
              3: 'var(--dsw-alias-border-l3)', 4: 'var(--dsw-alias-border-l4)' },
      hover: { DEFAULT: 'var(--dsw-alias-interactive-bg-hover)',
               active: 'var(--dsw-alias-interactive-bg-active)',
               solid: 'var(--dsw-alias-interactive-bg-hover-solid)' },
      btn: {
        primary: 'var(--dsw-alias-button-primary-fill)',
        'primary-hover': 'var(--dsw-alias-button-primary-hover)',
        elevated: 'var(--dsw-alias-button-elevated-fill)',
        'elevated-hover': 'var(--dsw-alias-button-floating-hover)',
        info: 'var(--dsw-alias-button-info-fill)',
        'info-hover': 'var(--dsw-alias-button-info-hover)',
      },
      accent: 'var(--dsw-alias-state-business-primary)',
      'accent-soft': 'var(--dsw-alias-state-business-tertiary)',
      link: 'var(--dsw-alias-link)',
      success: 'var(--dsw-alias-state-success-primary)',
      warn: { DEFAULT: 'var(--dsw-alias-state-warn-primary)',
              sec: 'var(--dsw-alias-state-warn-secondary)',
              soft: 'var(--dsw-alias-state-warn-tertiary)' },
      danger: 'var(--dsw-alias-state-error-primary)',
      done: 'var(--dsw-alias-state-done-primary)',
      code: { block: 'var(--dsw-alias-markdown-code-block)',
              banner: 'var(--dsw-alias-markdown-code-block-banner)',
              inline: 'var(--dsw-alias-markdown-inline-code)' },
    },
    borderRadius: { xs: 'var(--dsw-radius-xs)', sm: 'var(--dsw-radius-sm)',
                    md: 'var(--dsw-radius-md)', lg: 'var(--dsw-radius-lg)',
                    xl: 'var(--dsw-radius-xl)', panel: 'var(--dsw-radius-panel)' },
    boxShadow: { lv1: 'var(--dsw-shadow-lv1)', lv2: 'var(--dsw-shadow-lv2)',
                 lv3: 'var(--dsw-shadow-lv3)', soft: 'var(--dsw-elevation-soft)',
                 prominent: 'var(--dsw-elevation-prominent)' },
    transitionTimingFunction: { ds: 'var(--ds-ease-in-out)' },
    transitionDuration: { ds: 'var(--ds-transition-duration)',
                          'ds-fast': 'var(--ds-transition-duration-fast)',
                          'ds-slow': 'var(--ds-transition-duration-slow)' },
    fontFamily: { sans: 'var(--dsw-font-family)', mono: 'var(--ds-font-family-code)' },
  }
}
```

用法示例：`bg-app` `bg-sidebar` `bg-bubble` `text-ink` `text-ink-2` `text-ink-3` `border-line-3` `border-[0.5px]` `rounded-panel` `shadow-soft` `bg-btn-info` `text-danger` `bg-warn-soft` `border-warn-sec` `text-diving`。

**禁止**：`text-[#333]`、`bg-[rgba(...)]`、内联 `style={{color:'...'}}`（除动态几何值，如文本域高度、`--chat-w` 相关）。唯一例外：`src/components/**` 中的 `color-mix(...)` 也一律放进 `base.css` 的具名类。

### 7.2 `tokens.css`（浅色）与 `tokens-dark.css`（深色）取值表

**浅色 `:root` / 深色 `body[data-ds-dark-theme]`**

| 变量 | 浅色 | 深色 |
|------|------|------|
| `--dsw-alias-bg-base` | `#FFFFFF` | `rgb(21,21,23)` |
| `--dsw-alias-bg-layer-1` | `#FFFFFF` | `rgb(35,35,36)` |
| `--dsw-alias-bg-layer-2` | `#FFFFFF` | `rgb(44,44,46)` |
| `--dsw-alias-bg-layer-3` | `#FFFFFF` | `rgb(53,54,56)` |
| `--dsw-alias-bg-mask-1` | `rgba(0,0,0,.24)` | `rgba(0,0,0,.5)` |
| `--dsw-specific-sidebar-fill` | `rgb(249,250,251)` | `rgb(27,27,28)` |
| `--dsw-specific-bubble` | `rgb(237,243,254)` | `rgb(44,44,46)` |
| `--dsw-specific-input-major` | `#FFFFFF` | `rgb(44,44,46)` |
| `--dsw-specific-selector` | `rgb(245,246,247)` | `rgb(53,54,56)` |
| `--dsw-alias-markdown-code-block` | `rgb(249,250,251)` | `rgb(27,27,28)` |
| `--dsw-alias-markdown-code-block-banner` | `rgb(249,250,251)` | `rgb(44,44,46)` |
| `--dsw-alias-markdown-inline-code` | `rgb(250,250,250)` | `rgb(41,41,41)` |
| `--dsw-alias-label-primary` | `rgb(15,17,21)` | `rgb(249,250,251)` |
| `--dsw-alias-label-secondary` | `rgb(97,102,107)` | `rgb(207,211,214)` |
| `--dsw-alias-label-tertiary` | `rgb(129,133,140)` | `rgb(173,178,184)` |
| `--dsw-alias-label-caption` | `rgb(173,178,184)` | `rgb(129,133,140)` |
| `--dsw-alias-label-on-color` | `#FFFFFF` | `#FFFFFF` |
| `--dsw-alias-label-primary-bluish` | `rgb(14,48,116)` | `rgb(249,250,251)` |
| `--dsw-alias-label-deep-diving` | `color-mix(in srgb, rgb(65,118,230) 70%, rgb(23,37,84))` | `color-mix(in srgb, rgb(86,134,254) 55%, rgb(173,178,184))` |
| `--dsw-alias-label-deep-diving-shimmer` | `color-mix(in srgb, rgb(65,118,230) 30%, rgb(23,37,84))` | `color-mix(in srgb, rgb(147,197,253) 65%, rgb(122,170,255))` |
| `--dsw-alias-link` | `rgb(65,118,230)` | `rgb(122,170,255)` |
| `--dsw-alias-border-l1` | `rgba(0,0,0,.04)` | `rgba(255,255,255,.06)` |
| `--dsw-alias-border-l2` | `rgba(0,0,0,.10)` | `rgba(255,255,255,.12)` |
| `--dsw-alias-border-l3` | `rgba(0,0,0,.12)` | `rgba(255,255,255,.16)` |
| `--dsw-alias-border-l4` | `rgba(0,0,0,.16)` | `rgba(255,255,255,.20)` |
| `--dsw-alias-interactive-bg-hover` | `rgba(38,49,72,.06)` | `rgba(255,255,255,.08)` |
| `--dsw-alias-interactive-bg-active` | `rgba(38,49,72,.10)` | `rgba(255,255,255,.14)` |
| `--dsw-alias-interactive-bg-hover-solid` | `rgb(241,243,245)` | `rgb(53,54,56)` |
| `--dsw-alias-button-primary-fill` | `rgb(15,17,21)` | `rgb(249,250,251)` |
| `--dsw-alias-button-primary-hover` | `rgb(67,69,74)` | `rgb(235,238,242)` |
| `--dsw-alias-button-elevated-fill` | `#FFFFFF` | `rgb(67,69,74)` |
| `--dsw-alias-button-floating-hover` | `rgb(241,243,245)` | `rgb(53,54,56)` |
| `--dsw-alias-button-info-fill` | `rgb(65,118,230)` | `rgb(122,170,255)` |
| `--dsw-alias-button-info-hover` | `rgb(122,170,255)` | `rgb(65,118,230)` |
| `--dsw-alias-state-business-primary` | `rgb(65,118,230)` | `rgb(122,170,255)` |
| `--dsw-alias-state-business-tertiary` | `rgb(228,237,253)` | `rgb(52,65,91)` |
| `--dsw-alias-state-success-primary` | `rgb(34,197,94)` | `rgb(34,197,94)` |
| `--dsw-alias-state-warn-primary` | `rgb(245,158,11)` | `rgb(245,158,11)` |
| `--dsw-alias-state-warn-secondary` | `rgb(247,173,49)` | `rgb(247,173,49)` |
| `--dsw-alias-state-warn-tertiary` | `rgb(254,245,231)` | `rgb(39,36,31)` |
| `--dsw-alias-state-error-primary` | `rgb(236,19,19)` | `rgb(242,90,90)` |
| `--dsw-alias-state-done-primary` | `rgb(124,58,237)` | `rgb(167,139,250)` |
| `--dsw-alias-scrollbar-bg-l1` | `rgb(229,229,229)` | `rgb(60,60,61)` |
| `--dsw-alias-scrollbar-bg-l2` | `rgb(229,229,229)` | `rgb(84,85,87)` |
| `--dsw-alias-scrollbar-hover-l1` | `rgb(212,212,212)` | `rgb(84,85,87)` |
| `--dsw-alias-scrollbar-hover-l2` | `rgb(212,212,212)` | `rgb(101,103,107)` |
| `--dsw-alias-toast-bg` | `rgb(53,54,56)` | `rgb(67,69,74)` |

**仅浅色定义（几何/动效/字体，深色不覆盖）**

```css
:root {
  /* 字体栈 */
  --dsh-font-family-text-default: -apple-system, BlinkMacSystemFont, 'Segoe UI', 'PingFang SC',
    'Hiragino Sans GB', 'Microsoft YaHei', 'Helvetica Neue', Helvetica, Arial, sans-serif;
  --dsh-font-family-code-default: 'SF Mono', 'JetBrains Mono', 'Fira Code', Consolas,
    'Liberation Mono', Menlo, Courier, 'PingFang SC', 'Microsoft YaHei';
  --dsw-font-family: var(--dsh-font-family-text-default);
  --ds-font-family-code: var(--dsh-font-family-code-default);
  /* 圆角 / 动效 */
  --dsw-radius-xs: 4px;  --dsw-radius-sm: 8px;  --dsw-radius-md: 12px;
  --dsw-radius-lg: 16px; --dsw-radius-xl: 20px; --dsw-radius-panel: 28px;
  --ds-ease-in-out: cubic-bezier(0.4, 0, 0.2, 1);
  --ds-transition-duration: 0.2s;
  --ds-transition-duration-fast: 0.1s;
  --ds-transition-duration-slow: 0.3s;
  --dsw-focus-ring-width: 2px;
  /* 阴影 */
  --dsw-shadow-lv1: 0 2px 4px rgba(0,0,0,.05);
  --dsw-shadow-lv2: 0 4px 12px rgba(0,0,0,.02), 0 2px 8px rgba(0,0,0,.04);
  --dsw-shadow-lv3: 0 0 1px rgba(0,0,0,.2), 0 0 4px rgba(0,0,0,.02), 0 12px 32px rgba(0,0,0,.08);
  --dsw-elevation-soft: 0 0 0 0.5px var(--dsw-alias-border-l2),
                        0 4px 16px rgba(0,0,0,.03), 0 0 24px rgba(0,0,0,.03);
  --dsw-elevation-prominent: 0 0 0 0.5px var(--dsw-alias-border-l1),
                             0 4px 16px rgba(0,0,0,.04), 0 0 32px rgba(0,0,0,.06);
  /* 字体度量（字号由 JS 写到 html 上） */
  --dsh-content-font-size: 14px;
  --dsh-content-font-delta: calc(var(--dsh-content-font-size) - 14px);
  --dsh-body-line-height: calc(24px + var(--dsh-content-font-delta));
  --dsh-secondary-font-size: min(calc(var(--dsh-content-font-size) - 1px),
                                 max(13px, calc(var(--dsh-content-font-size) - 2px)));
  --dsh-secondary-line-height: calc(18px + var(--dsh-content-font-delta));
  --dsh-code-font-size: 11px;
  /* 侧栏几何 */
  --dsh-sidebar-width: 280px;
  --dsh-sidebar-rail-width: 56px;
  --dsh-sidebar-inline-padding: 8px;
  --dsh-sidebar-row-padding: 12px;
  --dsh-sidebar-label-gap: 6px;
  --dsh-sidebar-paint-inset: 3px;
  --workspace-toolbar-height: 36px;
  /* 输入卡几何 */
  --dsh-composer-min-docked: 36px;
  --dsh-composer-min-hero: 52px;
  --dsh-composer-max-height: calc(14 * var(--dsh-body-line-height) + 4px);
}
```

> 说明：源站还有一整套 `--dsw-static-*` 与未用到的 alias token；**本项目只落上表这些**（够 P0/P1 全部界面），避免令牌表膨胀。若后续加视觉项，从 `/tmp/_dsh_src/packages/client/ui-theme/src/styles/design-platform.css` 同名补。

### 7.3 `base.css` 必备复合类（其余样式一律用 Tailwind）

```css
html, body, #root { height: 100%; }
body {
  margin: 0;
  background: var(--dsw-alias-bg-base);
  color: var(--dsw-alias-label-primary);
  font-family: var(--dsw-font-family);
  font-size: var(--dsh-content-font-size);
  line-height: var(--dsh-body-line-height);
  -webkit-font-smoothing: antialiased;
}
.ds-body      { font-size: var(--dsh-content-font-size); line-height: var(--dsh-body-line-height); }
.ds-secondary { font-size: var(--dsh-secondary-font-size); line-height: var(--dsh-secondary-line-height); }
.ds-code      { font-family: var(--ds-font-family-code); font-size: var(--dsh-code-font-size); }
.ds-tabular   { font-variant-numeric: tabular-nums; }

/* 滚动条：5px，thumb 用 scrollbar token，非 hover 时透明（侧栏） */
.ds-scroll { scrollbar-width: thin; scrollbar-color: var(--dsw-alias-scrollbar-bg-l1) transparent; }
.ds-scroll::-webkit-scrollbar { width: 5px; height: 5px; }
.ds-scroll::-webkit-scrollbar-thumb { background: var(--dsw-alias-scrollbar-bg-l1); border-radius: 999px; }
.ds-scroll::-webkit-scrollbar-thumb:hover { background: var(--dsw-alias-scrollbar-hover-l1); }
.ds-scroll-sidebar::-webkit-scrollbar-thumb { background: transparent; }
.ds-scroll-sidebar:hover::-webkit-scrollbar-thumb,
.ds-scroll-sidebar:focus-within::-webkit-scrollbar-thumb { background: var(--dsw-alias-scrollbar-bg-l2); }

/* 焦点环：鼠标点击不显示，键盘显示 */
:focus-visible { outline: var(--dsw-focus-ring-width) solid var(--dsw-alias-state-business-primary);
                 outline-offset: -2px; }

/* 菜单/浮层玻璃表面 */
.ds-menu-surface {
  background: rgba(252, 253, 254, .7);
  -webkit-backdrop-filter: blur(40px) saturate(150%);
  backdrop-filter: blur(40px) saturate(150%);
  border-radius: var(--dsw-radius-lg);
  box-shadow: var(--dsw-elevation-prominent);
  padding: 4px;
}
body[data-ds-dark-theme] .ds-menu-surface { background: rgba(44, 44, 46, .7); }

/* 运行态 shimmer */
.ds-shimmer {
  background: linear-gradient(90deg, var(--dsw-alias-label-deep-diving),
              var(--dsw-alias-label-deep-diving-shimmer), var(--dsw-alias-label-deep-diving));
  background-size: 200% 100%;
  -webkit-background-clip: text; background-clip: text; color: transparent;
  animation: ds-shimmer 1.6s linear infinite;
}
@keyframes ds-shimmer { from { background-position: 200% 0 } to { background-position: -200% 0 } }

/* 运行态上方 0.5px 分隔线 */
.ds-running-sep { position: absolute; left: 0; right: 0; top: -4px; height: .5px;
  background: color-mix(in srgb, var(--dsw-alias-border-l1) 75%, var(--dsw-alias-border-l2)); }

/* 发送中旋转弧（800ms） */
@keyframes ds-spin { to { transform: rotate(360deg) } }
.ds-spin { animation: ds-spin .8s linear infinite; }

/* Hero 鲸鱼摆尾（hover） */
@keyframes ds-tail { 0%,100%{transform:rotate(0)} 50%{transform:rotate(-6deg)} }
.ds-tail-hover:hover .ds-tail-whale { animation: ds-tail 1.6s var(--ds-ease-in-out) infinite; }
```

### 7.4 命名与代码约定

| 项 | 约定 |
|----|------|
| 组件 | PascalCase 文件与导出同名（`ChatStream.tsx` → `export function ChatStream`）；一个文件一个主组件；辅助子组件可在同文件内非导出 |
| 非组件 | camelCase（`eventReducer.ts` → `applyEvent`） |
| 类型 | 一律来自 `@shared/types`，不新造同名类型；props 类型就近 `interface XxxProps` |
| 导入 | 前端用别名 `@/…`、`@shared/types`；后端用相对路径 `../shared/types`（例：`server/routes/x.ts` → `../../shared/types`） |
| 事件处理器 | `onXxx`；store action 为动词（`createSession`/`sendMessage`） |
| CSS 类 | Tailwind 原子类写组件内；几何 px 用任意值（`h-[38px]`/`mt-[12px]`）；**颜色只用 token 类** |
| 文案 | 全部放 `src/copy.ts`，组件不硬编码中文（除 `aria-label` 也从 copy 取） |
| 日期 | 一律 ISO 8601 UTC 字符串（`new Date().toISOString()`）；显示格式化只在 `time.ts` |
| 错误处理 | 后端抛 `ApiError`，统一 `errorHandler`；前端 `client.ts` 抛 `ApiError`，调用方 `try/catch` 后写 `bootError` 或行内提示，不 `alert` |
| ID | 服务端 `store.nextId('s'|'n'|'t'|'a')` 自增（`s_1`/`n_12`/`t_3`/`a_2`）；前端仅生成错误节点用 `err_<ts>` |
| 日志 | 服务端 `console.log('[turn]', turnId, name)`；不上日志库 |
| 依赖升级 | 版本用 `^`；`package-lock.json` 提交 |

### 7.5 关键几何速查（实现时对照 PRD §4.4）

| 项 | 值 |
|----|----|
| 侧栏 | 280（轨 56）/ `padding: 6px 8px` / 右分隔 `0.5px solid border-l3` |
| 品牌行 / 新建 / 分组头 / 会话行 / 设置行 | 60 / 38 / 36 / 32(min) / 42 |
| 会话行内距 | `padding: 5px 9px`（= 12−3），gap 6，圆角 12，字 14/20 |
| 标题栏 | 40（含 tab 76）`padding: 10px 28px 0 20px`，0.5px 底分隔 |
| 滚动区 | `padding: 16px 32px`，`overscroll-behavior-y: none` |
| 列宽 | `clamp(680px, 64cqw, 880px)`；输入卡 = 列宽 + 32 |
| 用户气泡 | `max-width: min(70.2% of 列宽, 82%)`，圆角 20，`padding: 10px 16px`，14/22 |
| 过程行 | 24 高，图标盒 16（内 14），gap 6，13/24，嵌套缩进 `margin-left: 22px; padding-left: 8px; border-left: .5px line-2` |
| 运行态行 | 28 高，`margin-top: 4px`，12/22，上方 0.5px 线 |
| 输入卡 | 圆角 28，`padding-top: 8px`，gap 12，阴影 `.ds-elevation-soft`，底部内距 4px，侧余量 16px |
| 输入工具行 | `padding: 4px 8px 8px`，两组 gap 12；圆形按钮 32；chip 28（`padding: 0 4px 0 8px`，max-w 360） |
| 审批卡 | 外 `padding: 8px 32px 12px`；卡 1px `warn-sec` + 圆角 20 + `input-major` + `shadow-lv2`；提示条 `padding: 10px 16px` 13/18；正文 `padding: 12px 16px 0` gap 6；标题 15/24 wt500 |
| 错误行 | `grid 10px 1fr auto` gap 8；点 8px；标题 13/20 wt600 |
| 按钮 | md 36 高 / 圆角 12 / `padding: 0 14px` / 14-22；sm 28 / 8 / 12 / 13-20 |
| 菜单 | 圆角 16（紧凑 12）、内距 4、行高 34、min-w 144 / max-w 360 |
| 遮罩 / 抽屉 | 遮罩 `bg-mask-1` z 70；抽屉 `inset: 0 auto 0 0` z 71 |

### 7.6 状态与交互统一规则

1. **何时显示 Hero**：`nodes[activeSessionId]?.length ?? 0 === 0`（含无会话）→ Hero + `Composer variant="hero"`；否则滚动流 + `Composer variant="docked"`（PRD §5.5 空态判定）。
2. **占位文案**：Hero → `描述你想要构建的内容, / 调用指令, @ 文件或对话`；docked → `发消息或创建任务, / 调用指令, @ 文件或对话`（`src/copy.ts`）。无工作区时 `选择一个工作区开始`。
3. **发送按钮状态机**：`running` → 停止（圆底保持满色）；`sending` → 旋转弧；`text.trim()===''` → 禁用 opacity .4；否则发送。
4. **审批倒计时**：以 `approval.expiresAt` 计算剩余秒（缺省 120s 常量）；到 0 只禁用按钮，不做本地判定（等 `approval.resolved`）。
5. **错误呈现**：交互错误（400/409/网络）→ 行内文字（设置页/输入卡下方 13/18 `text-danger`），不弹窗、不插入聊天流；只有服务端 `error` 事件才进聊天流成为错误行。
6. **操作行显示**：最新助手消息恒显；其余 `group-hover` 显。复制用 `navigator.clipboard.writeText`，失败静默。
7. **键盘**：Enter 发送 / Shift+Enter 换行 / `⌘N` 新建会话（`keydown` 全局监听，输入法组合期间忽略 `isComposing`）/ Esc 关抽屉或菜单。
8. **停止后**：尾部 `已中断` 标记依附于"最后一个 `kind==='text'` 的助手节点"，依据 `lastTurnStatus[sessionId]==='stopped'` 判定。

---

## 8. 待明确事项与风险

### 8.1 待明确（不阻塞开发，已按下列假设实现）

| # | 事项 | 本设计采用 |
|---|------|-----------|
| U1 | 是否需要 Electron 桌面壳 | **否**，纯 Web（不含 vibrancy，深色用不透明 `rgb(27,27,28)`） |
| U2 | 会话是否落盘 | **否**，内存；进程重启清空（PRD 允许） |
| U3 | Wordmark 是否沿用源 SVG path | **沿用以保相似度**，保留 MIT 署名注释（源 `ui-primitives` / 仓库 `LICENSE`） |
| U4 | 模式 chip 文案（源应用未在 PRD §4.6 给出） | 采用 `智能体` + 下拉箭头，**静态不可点**；文案集中在 `copy.modeLabel`，一处可换 |
| U5 | "允许一次" 按钮 | 不实现（PRD 列为"可附"） |
| U6 | 模型列表内容 | 演示数据：`deepseek-v4`、`deepseek-v4-reasoner`（reasoning）、`mock-error`（`演示 · 错误剧本`，用于触发 P0-10） |
| U7 | "收为轨" 与"折叠宽度"是否用户可拖 | **不拖**（`sidebarWidth` 固定 280 / 56，为 P2 预留字段） |
| U8 | 深色玻璃菜单底色精确值 | 源站未在 PRD 给出 → 用 `rgba(44,44,46,.7)` 近似（仍走 token 类 `.ds-menu-surface`） |
| U9 | "⌘N 提示 + 右侧 8px 渐隐遮罩" 实现方式 | CSS 渐变 `mask-image: linear-gradient(to right, #000 calc(100% - 8px), transparent)`；遮罩用 `::after` 覆盖，不引入图片 |
| U10 | 时间显示格式（侧栏行尾 12/18） | 当日 `HH:mm`；昨日 `昨天`；更早 `MM/DD`（`time.ts` 实现） |

### 8.2 风险与对策

| # | 风险 | 影响 | 对策（已写入实现约定） |
|---|------|------|------------------------|
| R1 | SSE `event: error` 与 `EventSource` 网络错误同名 | 混淆「服务端错误行」与「断线重连」 | `events.ts` 用 `ev instanceof MessageEvent && typeof ev.data === 'string'` 判别（§3.5）；网络错误仅触发 `onDisconnected` 标记 |
| R2 | Vite 代理缓冲 SSE 导致"不流式" | 视觉验收失败（看不到逐字） | 响应头 `no-cache, no-transform` + `X-Accel-Buffering: no` + `res.flushHeaders()`；每块 `res.write` 后立即 `flush`（Node 默认即刷）；测试用 `sseCollect` 断言 ≥3 帧间隔 |
| R3 | 订阅晚于事件 → 丢帧/重复 | 状态漂移（正文重复或缺失） | 采用 D8：**pending 轮次由首个订阅者启动**；重连靠 `Last-Event-ID` 增量回放；刷新靠快照 `activeTurn.cursor` |
| R4 | 组件内出现裸色值 | 深色主题/验收配色失败 | PRD §6 自检：在 `src/components` 下执行 `grep -rnE "#[0-9a-fA-F]{3,6}b\|rgba?\("` 应为空（除 `color-mix` 已集中到 `base.css`） |
| R5 | Tailwind 类名与 token 名混淆（如 `border-l3` 与 `border-l`） | 样式不生效 | 颜色分组命名：行/边为 `line-1..4`，文字 `ink/ink-2/ink-3/ink-4`，避免与方向前缀冲突 |
| R6 | `container-type: inline-size` / `cqw` 兼容性 | 列宽失准 | 先写 `--chat-w: clamp(680px, 64%, 880px)` 回退，再以 `cqw` 覆盖；QA 用 1440 与 1024 两档核对 |
| R7 | 未做消息虚拟化，长会话卡顿 | 极端用例性能 | 剧本每轮 ≤ 20 节点；验收不涉及长会话；如需要再加 `content-visibility: auto`（不改架构） |
| R8 | `react-markdown@9` 仅 ESM + 只在 Vite 转译 | vitest 若导入组件会失败 | 测试只测 `eventReducer`（纯 TS）与后端（`server/**`），**不渲染 React 组件**（无需 jsdom） |
| R9 | 端口被占用（5173/8787） | 启动失败 | `strictPort: true`；后端 `listen` 的 `error` 事件打印明确中文提示并 `process.exit(1)` |
| R10 | 重复点击发送导致并发轮次 | 400/409 竞态 | 前端 `sending` 闸门 + `activeTurnId!==null` 禁用发送；服务端 409 `turn_running` 兜底 |
| R11 | 审批超时与用户点击竞态 | 卡片状态不一致 | 服务端是唯一裁判：超时先 resolve('deny') 并广播 `approval.resolved`；后到的 POST 返回 409 `approval_closed`，前端忽略（卡片已禁用） |
| R12 | 中文字体缺失导致度量偏差 | 行高/截断不齐 | 只依赖系统栈（无 webfont 加载失败面）；关键高度全部写死 px（如 38/32/24），不依赖文字度量 |
| R13 | 停止生成时 `sleep` 未及时抛错 | 停止延迟（>1s 才停） | `sleep` 实现为 `Promise.race([timer, stopSignal])`，`stop()` 立刻 reject；每个分块前检查 `ctx.stopped` |
| R14 | 任务粒度大（T03/T04 文件多） | 交付时间 | 两任务均已给出逐文件职责 + 几何值 + Props 表；T04 不依赖 T05，可并行；QA 可在 T02 完成后先做接口测试 |

### 8.3 验收对照（PRD §6 → 实现落点）

| 验收维度 | 落点 |
|----------|------|
| 布局（280 / 列宽 clamp / 输入卡圆角 28 / 标题栏 40 / <1024 轨 / <768 抽屉） | §7.5 + `AppFrame` + `ChatColumn`（T03/T04） |
| 配色（浅/深关键表面） | §7.2 全表已覆盖 bg-base、sidebar-fill、bubble、input-major、审批条、发送按钮、链接、三级文字、四级边框 |
| 排版（14/24、次级 13、标题阶梯、品牌 18/24 wt600、代码字体栈） | §7.2 字体度量 + `base.css` `.ds-body/.ds-secondary/.ds-code` + Wordmark SVG（size 24 → 高 24，视觉等同 18/24 品牌名行高） |
| 组件几何（≥15 项） | §7.5 速查表（20+ 项） |
| 视觉状态（§4.5 全量） | 4 种剧本 + `/error` 触发（T02）+ T04 组件 |
| 交互（CRUD/发送/流式/停止/审批两分支/主题字号/刷新恢复） | C1–C6 时序图 |
| 契约（13 端点 + 11 事件 + 统一错误体） | §3.4/§3.5 + `tests/api.contract.test.ts` + `tests/sse.replay.test.ts` |
