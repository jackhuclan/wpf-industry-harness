---
name: scadaskill
description: 根据上位机 SCADA/加压站/泵站监控需求（含 Modbus 采集、报警、趋势、联锁、台账等），基于仓库现有宿主骨架与通用插件，确定性生成完整上位机项目并构建为可运行 exe；当用户要求「按某 SCADA 需求生成上位机项目/exe、装配骨架与插件」时使用。
agent_created: true
---

# SCADA 上位机项目生成技能

## 概述

把一段 SCADA 需求（通常来自需求文档、公众号文章或用户口述）转换为**真实可编译、可运行**的上位机项目，并产出 exe。核心是固化一条已验证的确定性链路：

`需求 → 装配描述(AssemblySpec) → 复制宿主骨架 → 集成插件包 → restore/build/publish → exe`

遵循项目架构铁律（见 `AGENTS.md` §4）：LLM 只做「理解需求 + 填 schema」，不生成业务逻辑代码；装配代码零逻辑；宿主骨架与插件分离；生成项目落在 `projects/{项目名称}/`，绝不注册进 `HmiBuilder.slnx`。

**目录布局（源码与产物分离，按项目名隔离）：**

```
projects/{项目名称}/
  ├── source/              # 复制的模板源码 + 装配清单（Host.csproj / AppAssembly.cs / assembly-spec.json）
  │     └── bin,obj/       # 构建中间产物（dotnet 在 source/ 内执行）
  └── output/{版本}/       # 发布的 exe 与依赖 dll（publish -o 指向此处）
```

- `source/` 与 `output/` 互不覆盖；不同项目独占各自 `projects/{项目名称}/` 子目录。
- 目录不存在时脚本自动创建；复制采用幂等覆盖，绝不删除整目录（避免误删其他项目文件）。

## 何时使用

- 用户给出 SCADA/监控/采集需求，要求「生成完整上位机项目」「build 成 exe」「用现有模板和插件装配」。
- 需求中出现关键词：加压站 / 泵站 / SCADA / Modbus / 实时点位 / 报警 / 趋势曲线 / 液位 / 压力 / 流量 / 联锁 / 台账。
- 用户明确要求「先创建/调用 scadaskill 再构建」时，本技能即入口。

## 工作流

### 第 1 步：解析需求为插件清单（填 schema）

从需求文本确定性抽取能力点，映射到插件 ID（详见 `references/plugin-catalog.md`）：

| 需求能力 | 插件 ID |
|----------|---------|
| Modbus TCP 采集 | `hmi.driver.modbus-tcp` |
| 报警/阈值/告警 | `hmi.logic.alarm-engine` |
| 趋势/历史曲线 | `hmi.ui.trend-chart` |

规则：
- 只要需求涉及数据采集，必须含协议驱动插件（缺省 Modbus TCP）。
- 出现「报警/告警/阈值/联锁」→ 加 `hmi.logic.alarm-engine`。
- 出现「趋势/曲线/历史/回放」→ 加 `hmi.ui.trend-chart`。
- 未在白名单的插件不得装配（脚本强制校验）。

### 第 2 步：调用生成脚本

在仓库根目录执行（脚本自身完成复制骨架、写装配清单、集成插件、restore/build/publish）：

```bash
python src/HmiBuilder/skills/scadaskill/scripts/generate_scada_project.py \
  --repo-root <仓库根绝对路径> \
  --project-name PumpScada \
  --version 1.0.0 \
  --template-id scada-default \
  --plugins "hmi.driver.modbus-tcp,hmi.logic.alarm-engine,hmi.ui.trend-chart" \
  --plugin-version 0.1.0 \
  --app-title "智慧加压站 SCADA 监控系统"
```

脚本向 stdout 打印**一行 JSON**，含 `projectDir` / `sourceDir` / `exePath` / `plugins` / `build` 等字段；失败时退出码非 0 且错误写 stderr。

### 第 3 步：核验产物（含 GUI 实际启动验证，强制）

- 项目目录：`projects/{project-name}/`，其下 `source/` 含 `Host.csproj`、`AppAssembly.cs`、`assembly-spec.json` 与宿主骨架文件。
- exe：`projects/{project-name}/output/{version}/HmiBuilder.Host.exe`（Windows）。
- 三个插件 dll 应出现在 exe 同目录（从私有源拉包，验证插件闭环）。
- 绝不把生成项目加入 `HmiBuilder.slnx`。
- **GUI 实际启动验证（强制，见 `AGENTS.md` §6.0）**：仅 PE 头有效不算「可运行」，必须实际启动 exe 并确认进入 GUI 事件循环：
  ```bash
  python src/HmiBuilder/skills/scadaskill/scripts/verify_gui_launch.py \
    --exe "projects/{project-name}/output/{version}/HmiBuilder.Host.exe" --wait-seconds 8
  ```
  判定 `success=true`；GUI 平台再核对主窗口标题非空（Windows 用 PowerShell `MainWindowTitle`）；验证后必须清理进程。

### 第 4 步：反馈

汇总：项目目录绝对路径、exe 绝对路径、构建结果（0 警告 0 错误）、装配的插件清单。

## 前置依赖与异常处理

| 依赖 | 检查方式 | 失败处理 |
|------|----------|----------|
| 私有 NuGet 源 `http://localhost:5000/v3/index.json` | `curl -s -o /dev/null -w "%{http_code}" <url>` 返回 200 | 启动本地私有源后再跑；插件包未发布则先 `dotnet pack` + `dotnet nuget push` |
| 插件包版本 | 私有源 `.../v3/package/{id}/index.json` 含目标版本 | 用 `--plugin-version` 指定已发布版本 |
| 宿主骨架 | `templates/host-skeleton/` 存在且无 bin/obj 残留 | 从仓库恢复模板 |
| 生成项目脱离仓库根 | 无 `Directory.Build.props` 会报 NETSDK1241（TFM 为空） | 必须在仓库根下 `--repo-root` 运行 |

退出码语义：1=通用异常，2=参数/白名单错误，3=restore 失败，4=build 失败，5=publish 失败，6=未找到 exe。

## 资源

- `scripts/generate_scada_project.py` —— 确定性生成与构建脚本（唯一执行入口）。
- `scripts/verify_gui_launch.py` —— GUI 实际启动验证脚本（强制，见 AGENTS.md §6.0）。
- `references/plugin-catalog.md` —— 插件能力清单、意图映射与 CPM/私有源约定。
