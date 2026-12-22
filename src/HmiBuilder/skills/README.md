# skills —— 技能统一目录

本目录是 `HmiBuilder` 应用的**技能（skill）统一存放目录**。后续所有「新增技能」一律放入本目录，遵循本 README 约定的结构。

## 定位

- 本目录存放**技能定义**，区别于以下两个既有概念，三者职责不重叠、不得混放：

| 目录 | 定位 | 内容形态 |
|------|------|----------|
| `src/HmiBuilder/skills/`（本目录） | 应用内「技能」定义 | 技能描述 + 参数 schema + 行为脚本/配置（非编译型 UI 源） |
| `src/HmiBuilder.Core/Skills/` | 统一技能管理代码 + 上位机 Agent 的**领域 skill**（决策 D8） | C# 代码（`SkillCatalog`/`SkillDiscoverer`/`IDomainSkill`/`ScadaSkill`） |
| `src/plugins/` | 通用能力**插件**（NuGet 五件套） | `Hmi.Plugin.*` 工程（代码 + manifest + README + 默认配置 + 契约声明） |

## 目录约定

每个技能占用一个独立子目录，结构如下：

```
skills/
  <技能名>/                 # 每个技能一个子目录（技能名使用 kebab-case）
    SKILL.md               # 技能定义入口（含 frontmatter：name / description）
    agents/                # 可选：技能的行为/提示配置（如 openai.yaml）
    _user_meta.json        # 可选：技能安装来源元信息
    ...                    # 该技能所需的脚本 / 配置 / 资源
```

> 当前已有技能：`grilling/`（压力测试式提问技能）、`ui-ux-pro-max/`（UI/UX 设计智能）。

## 动态发现与加载机制（技能管理）

本目录的技能**不需要在代码里登记**——由 `HmiBuilder.Core.Skills` 命名空间提供的一套机制动态发现、解析、校验与加载：

| 类型 | 文件 | 职责 |
|------|------|------|
| `SkillMetadata` | `SkillMetadata.cs` | 技能元数据快照（名/描述/来源/路径），目录型与代码型统一归一化 |
| `SkillFrontMatterParser` | `SkillFrontMatterParser.cs` | 解析 SKILL.md 的 YAML frontmatter（`name`/`description`），零外部依赖 |
| `SkillValidator` | `SkillValidator.cs` | 校验技能名（kebab-case）与描述（必填） |
| `SkillDiscoverer` | `SkillDiscoverer.cs` | 扫描本目录，逐子目录发现技能；无效技能跳过并记录错误 |
| `SkillCatalog` | `SkillCatalog.cs` | 统一技能目录，聚合目录定义型 + 代码型（`IDomainSkill`），提供 Find/Search/All 查询 |

核心原则：**技能列表完全由磁盘目录决定，无硬编码**。新增 / 删除 / 更新一个技能（子目录），下次 `Discover` / 搜索即可自动生效，无需改动核心代码。

## 新增技能规范

1. 每个技能放在 `skills/<技能名>/` 下，技能名用 kebab-case（如 `modbus-diagnose`）。
2. 每个技能目录须含一个 `SKILL.md` 作为入口，**frontmatter 必须含 `name`（kebab-case）与 `description`（一句话用途）**，正文写明：触发条件、输入参数、输出、边界与异常处理。缺 `name`/`description` 或名字非法的技能会被发现器跳过并记录错误。
3. 技能只做「能力描述 + 参数声明」，不得包含 UI 编译源（`.axaml`/`.cs`）；需要可执行逻辑时以脚本/配置形式放入技能目录。
4. 若技能需要 C# 领域能力，应复用到 `HmiBuilder.Core.Skills` 的既有契约（含 `IDomainSkill`），而非在本目录内重新实现。

## 命名空间说明

`skills/` 是**内容/资源目录**，不属于 C# 命名空间（`HmiBuilder.*`）范畴，其中的 `.cs` 文件（若有）不参与应用编译绑定，仅作为技能附属脚本存在。
