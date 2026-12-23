# 插件能力清单与装配约定

## 通用能力插件（src/plugins/，可跨客户复用）

| 插件 ID | 工程 | NuGet 包 | 版本 | 能力关键词 | 发布 topic | 订阅 topic |
|---------|------|----------|------|-----------|-----------|-----------|
| `hmi.driver.modbus-tcp` | `Hmi.Plugin.ModbusTcp` | 同名 | 0.1.0 | Modbus TCP / 采集 / 实时点位 | `device.modbus.*.*` | — |
| `hmi.logic.alarm-engine` | `Hmi.Plugin.AlarmEngine` | 同名 | 0.1.0 | 报警 / 阈值 / 四级 / 死区 / 确认 | `alarm.*` | `device.modbus.*.*` |
| `hmi.ui.trend-chart` | `Hmi.Plugin.TrendChart` | 同名 | 0.1.0 | 趋势 / 曲线 / 历史 / 回放 | — | `device.modbus.*.*` |

- 三插件均依赖核心库 `hmi.core.contracts`（由 `Hmi.Abstractions` 包提供，宿主骨架自带，豁免装配）。
- topic 契约可连接：Modbus 发布 `device.modbus.*.*`，报警与趋势订阅同模式，`AssemblyValidator` 连接校验通过。

## 需求 → 插件确定性映射

- 采集/协议（Modbus TCP / RTU / OPC UA / S7）→ 对应驱动插件；缺省 `hmi.driver.modbus-tcp`。
- 报警/告警/阈值/联锁/高高限 → `hmi.logic.alarm-engine`。
- 趋势/曲线/历史/回放/时间窗 → `hmi.ui.trend-chart`。
- 加压站类需求（文章场景）：5 泵 + 5 水箱、PT/LT/FE 点位、水锤冲击、低液位报警 → 三个插件全装配。

## 装配 schema（AssemblySpec）

生成的 `assembly-spec.json` 形状：

```json
{
  "appName": "PumpScada",
  "appTitle": "智慧加压站 SCADA 监控系统",
  "version": "1.0.0",
  "templateId": "scada-default",
  "plugins": [
    { "pluginId": "hmi.driver.modbus-tcp", "parameters": {} },
    { "pluginId": "hmi.logic.alarm-engine", "parameters": {} },
    { "pluginId": "hmi.ui.trend-chart", "parameters": {} }
  ]
}
```

## 路径与 CPM 约定（不可违反）

- 生成项目目录布局（源码与产物分离、按项目名隔离）：
  - 项目根：`projects/{项目名称}/`（仅含 `source/` 与 `output/` 两个子目录）。
  - 模板源码：`projects/{项目名称}/source/`——复制的宿主骨架 + 装配清单（`Host.csproj`/`AppAssembly.cs`/`assembly-spec.json`），dotnet restore/build/publish 的 cwd。
  - 发布产物：`projects/{项目名称}/output/{版本}/`——publish `-o` 用绝对路径指向此处，含 exe 与插件 dll。
  - 原始约定由 `Hmi.Abstractions.Assembly.ProjectPaths` 定义，脚本内复刻同款 Clean 逻辑并追加 `source/` 层。
- 目录不存在时自动创建；复制为幂等覆盖（不删除整目录），不触碰 `source/` 之外的文件，避免误删其他项目。
- 宿主骨架：`templates/host-skeleton/`，复制时排除 `bin/` `obj/`，绝不修改原模板。
- 生成项目在仓库根下，会继承 `Directory.Build.props`（TFM=net10.0）与 `Directory.Packages.props`（CPM=true）。因此：
  - 生成项目**不得**脱离仓库根运行（否则 NETSDK1241：TargetFramework 为空）。
  - 插件包版本不能在 `PackageReference` 内联写 `Version`（NU1008），须在生成工程内用 `<PackageVersion Include=... Version=... />` 本地补齐（根 `Directory.Packages.props` 未声明这些插件包，无冲突）。
- 私有 NuGet 源：`http://localhost:5000/v3/index.json`（`host-skeleton/nuget.config` 的 `hmi-private`），packageSourceMapping 把 `hmi.*` 映射到该源。

## 装配校验（脚本已前置白名单）

`Hmi.Abstractions.Assembly.AssemblyValidator` 规则：AppName 非空、至少一个插件、插件 ID 在清单中、无重复、依赖已装配、topic 生产者/消费者可连接。脚本的白名单校验是其前置简化版，保证不会装配未知包。
