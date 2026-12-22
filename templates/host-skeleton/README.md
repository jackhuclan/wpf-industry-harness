# 宿主骨架模板（host-skeleton）

这是「通用上位机 Agent」的**宿主骨架模板**，与 agent 工程（`HmiBuilder.slnx`）分离维护。

## 定位

- 模板是**独立**的宿主骨架：复制到 `projects/{项目名称}/` 后，`dotnet restore` 会从 NuGet 源（公共源 + 私有源）拉取依赖，无需引用本地工程即可编译。
- 运行时契约与装配能力（`Hmi.Abstractions.Contracts/Bus/Plugins/Assembly/Templates`）由 **`Hmi.Abstractions` NuGet 包**提供（非内嵌），与 agent 侧的 skill（`HmiBuilder.Core.Skills`）解耦。

## 结构

```
templates/host-skeleton/
├─ Host.csproj            # 宿主工程文件（PackageReference 引用 Hmi.Abstractions）
├─ Program.cs             # 应用入口
├─ App.axaml(.cs)         # Avalonia 应用 + 主题资源加载
├─ MainWindow.axaml(.cs)  # 主窗口（工业主题样例）
├─ PluginLoader.cs        # 插件目录扫描 + 反射加载 IPluginBootstrapper
├─ HostBootstrapper.cs    # 组合根：事件总线单例 + 装配插件
└─ Styles/                # 工业主题（Tokens/Metrics/Base）
```

## 使用（客户项目打包流程）

1. **复制模板** → `projects/{项目名称}/`
2. **集成插件** → 把该客户项目所需的插件（.nupkg 或 dll）放入
3. **打包 exe** → `dotnet publish` 生成可执行文件

> 铁律：**打包过程绝不修改 `templates/host-skeleton/` 里的原始骨架**；客户项目之间互不干扰，各自独立复制。模板目录不得残留 `bin/`、`obj/` 等构建产物。
