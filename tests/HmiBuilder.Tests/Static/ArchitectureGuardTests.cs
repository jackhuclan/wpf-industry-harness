using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using HmiBuilder.Core.Abstractions;
using HmiBuilder.Core.Events;
using HmiBuilder.Core.Models;
using Xunit;

namespace HmiBuilder.Tests.Static;

/// <summary>
/// 静态合规守卫（QA 独立编写，对应 ARCHITECTURE §7.8 / §7.9 与 PRD §6「契约」）：
/// 无裸色值、具体实现只在组合根、Core 零 UI 依赖、CPM 无 csproj 版本号、编译绑定 x:DataType、
/// Token 键齐备、样式类白名单、契约形状（12 方法 / 11 事件 / 枚举 / DTO）。
/// </summary>
public class ArchitectureGuardTests
{
    private static readonly string Root = FindRepoRoot();

    private static readonly string[] BareColorExemptFiles =
    [
        "Styles/Tokens.axaml",
        "Styles/Metrics.axaml",
        "Controls/BrandWordmark.cs",
        "Controls/FishLogo.cs",
    ];

    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "HmiBuilder.sln")) ||
                File.Exists(Path.Combine(dir.FullName, "HmiBuilder.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("未找到仓库根（HmiBuilder.sln / HmiBuilder.slnx）");
    }

    private static IEnumerable<string> SourceFiles(string relativeDir, params string[] patterns)
    {
        string full = Path.Combine(Root, relativeDir);
        foreach (string pattern in patterns)
        {
            foreach (string file in Directory.EnumerateFiles(full, pattern, SearchOption.AllDirectories))
            {
                string normalized = file.Replace('\\', '/');
                if (normalized.Contains("/bin/", StringComparison.Ordinal) || normalized.Contains("/obj/", StringComparison.Ordinal))
                {
                    continue;
                }

                yield return file;
            }
        }
    }

    private static string Relative(string path)
    {
        return Path.GetRelativePath(Root, path).Replace('\\', '/');
    }

    [Fact]
    public void NoBareColorLiterals_OutsideTokensMetricsAndWordmarks()
    {
        var colorPattern = new Regex(@"#[0-9A-Fa-f]{3,8}\b|rgba?\(", RegexOptions.Compiled);
        var violations = new List<string>();
        foreach (string file in SourceFiles("src/HmiBuilder", "*.axaml", "*.cs").Where(f => f.EndsWith(".axaml", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal)))
        {
            string rel = Relative(file);
            if (BareColorExemptFiles.Any(exempt => rel.EndsWith(exempt, StringComparison.Ordinal)))
            {
                continue;
            }

            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                if (colorPattern.IsMatch(lines[i]))
                {
                    violations.Add($"{rel}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        Assert.True(violations.Count == 0, "发现裸色值：\n" + string.Join('\n', violations));
    }

    [Fact]
    public void ScriptedHarnessBackend_AppearsOnlyInCompositionRoot()
    {
        var violations = new List<string>();
        foreach (string file in SourceFiles("src/HmiBuilder", "*.cs", "*.axaml"))
        {
            string rel = Relative(file);
            if (rel == "src/HmiBuilder/Bootstrapper.cs")
            {
                continue;
            }

            if (File.ReadAllLines(file).Any(line => line.Contains("ScriptedHarnessBackend", StringComparison.Ordinal)))
            {
                violations.Add(rel);
            }
        }

        Assert.True(violations.Count == 0, "具体实现越出组合根：" + string.Join(", ", violations));
    }

    [Fact]
    public void ViewsAndViewModels_DoNotDependOnBackendContractOrMockNamespace()
    {
        // 任何视图/控件都不得引用后端契约或实现；VM 可用抽象接口与 HarnessException（PRD §5.4 错误通道），
        // 但禁止具体实现类型与 Mock 命名空间（ARCHITECTURE §1.8 / §7.9）。
        var violations = new List<string>();
        foreach (string file in SourceFiles("src/HmiBuilder/Views", "*.cs", "*.axaml")
                     .Concat(SourceFiles("src/HmiBuilder/Controls", "*.cs")))
        {
            string rel = Relative(file);
            string text = File.ReadAllText(file);
            foreach (string pattern in new[] { "IHarnessBackend", "HarnessException", "ScriptedHarnessBackend", "HmiBuilder.Core.Mock" })
            {
                if (text.Contains(pattern, StringComparison.Ordinal))
                {
                    violations.Add($"{rel} → {pattern}");
                }
            }
        }

        foreach (string file in SourceFiles("src/HmiBuilder/ViewModels", "*.cs"))
        {
            string rel = Relative(file);
            string text = File.ReadAllText(file);
            foreach (string pattern in new[] { "ScriptedHarnessBackend", "HmiBuilder.Core.Mock" })
            {
                if (text.Contains(pattern, StringComparison.Ordinal))
                {
                    violations.Add($"{rel} → {pattern}");
                }
            }
        }

        Assert.True(violations.Count == 0, "视图/VM 越界依赖：" + string.Join("; ", violations));
    }

    [Fact]
    public void CoreProject_HasNoAvaloniaReference_AndUsesAgentFrameworkPackage()
    {
        // 需求变更（真实 DeepSeek 对话）：Core 允许引用 Microsoft Agent Framework 等非 UI 包，但仍禁止 Avalonia 与项目反向引用。
        // 架构演进：Core 允许 ProjectReference 到 Hmi.Abstractions（上位机运行时契约基础层），但禁止引用 Avalonia 或反向引用上层工程。
        string csproj = Path.Combine(Root, "src/HmiBuilder.Core/HmiBuilder.Core.csproj");
        string csprojText = File.ReadAllText(csproj);
        Assert.DoesNotContain("Avalonia", csprojText, StringComparison.Ordinal);
        // 仅允许 ProjectReference 指向 Hmi.Abstractions（更底层契约库）。
        foreach (Match m in Regex.Matches(csprojText, @"<ProjectReference\s+Include=""([^""]+)"""))
        {
            Assert.EndsWith("Hmi.Abstractions.csproj", m.Groups[1].Value, StringComparison.Ordinal);
        }
        Assert.Contains("Microsoft.Agents.AI.OpenAI", csprojText, StringComparison.Ordinal);

        var violations = new List<string>();
        foreach (string file in SourceFiles("src/HmiBuilder.Core", "*.cs"))
        {
            if (File.ReadAllLines(file).Any(line => line.Contains("Avalonia", StringComparison.Ordinal)))
            {
                violations.Add(Relative(file));
            }
        }

        Assert.True(violations.Count == 0, "Core 源码出现 Avalonia：" + string.Join(", ", violations));
    }

    [Fact]
    public void CsprojFiles_UseCentralPackageManagement_NoVersionAttributes()
    {
        string[] csprojs = [.. SourceFiles("src", "*.csproj"), .. SourceFiles("tests", "*.csproj")];
        // src 下工程：Hmi.Abstractions / HmiBuilder.Core / HmiBuilder + src/plugins/ 三个通用能力插件（Hmi.Plugin.*）共 6 个；
        // 加上 tests 下 1 个，共 7 个。
        Assert.Equal(7, csprojs.Length);
        foreach (string csproj in csprojs)
        {
            string text = File.ReadAllText(csproj);
            // CPM 约束：PackageReference 不得内联版本（版本统一由 Directory.Packages.props 管理）。
            // 注意：工程自身的 <Version>（独立版本号）是允许的——各插件/契约库独立维护版本。
            Assert.False(
                Regex.IsMatch(text, @"<PackageReference[^>]*\sVersion\s*=", RegexOptions.IgnoreCase),
                $"PackageReference 不得内联版本（应走 CPM）：{Relative(csproj)}");
        }

        string packages = File.ReadAllText(Path.Combine(Root, "Directory.Packages.props"));
        Assert.Contains("ManagePackageVersionsCentrally>true<", packages, StringComparison.Ordinal);
        Assert.Contains("Avalonia\" Version=\"12.0.4", packages, StringComparison.Ordinal);
        Assert.Contains("xunit.v3\" Version=\"3.2.2", packages, StringComparison.Ordinal);
        Assert.DoesNotContain("Avalonia\" Version=\"12.1.1", packages, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryViewAxaml_DeclaresCompiledBindingDataType_AndEveryDataTemplateToo()
    {
        string[] viewFiles = [.. SourceFiles("src/HmiBuilder/Views", "*.axaml"), .. SourceFiles("src/HmiBuilder", "App.axaml"), .. SourceFiles("src/HmiBuilder", "MainWindow.axaml")];
        Assert.NotEmpty(viewFiles);
        foreach (string file in viewFiles)
        {
            string text = File.ReadAllText(file);
            Assert.True(text.Contains("x:DataType", StringComparison.Ordinal), $"缺少 x:DataType：{Relative(file)}");

            foreach (string line in text.Split('\n'))
            {
                if (line.Contains("<DataTemplate", StringComparison.Ordinal))
                {
                    Assert.True(line.Contains("x:DataType", StringComparison.Ordinal), $"DataTemplate 缺少 x:DataType：{Relative(file)} :: {line.Trim()}");
                }
            }
        }

        // 样式资源文件不得引入数据上下文绑定（免 x:DataType 的前提）。
        foreach (string file in SourceFiles("src/HmiBuilder/Styles", "*.axaml"))
        {
            string text = File.ReadAllText(file);
            Assert.DoesNotContain("{Binding", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TokensAxaml_LightAndDarkHaveParity_AndCoverRequiredKeys()
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XNamespace av = "https://github.com/avaloniaui";
        XDocument doc = XDocument.Load(Path.Combine(Root, "src/HmiBuilder/Styles/Tokens.axaml"));
        XElement themeDicts = doc.Root!.Element(av + "ResourceDictionary.ThemeDictionaries")!;
        Dictionary<string, XElement> byTheme = themeDicts.Elements(av + "ResourceDictionary")
            .ToDictionary(e => (string)e.Attribute(x + "Key")!, e => e, StringComparer.Ordinal);

        Assert.Equal(["Dark", "Light"], byTheme.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());

        HashSet<string> lightKeys = KeysOf(byTheme["Light"], x);
        HashSet<string> darkKeys = KeysOf(byTheme["Dark"], x);
        Assert.Equal(lightKeys.OrderBy(k => k, StringComparer.Ordinal), darkKeys.OrderBy(k => k, StringComparer.Ordinal));

        string[] required =
        [
            "dsw-alias-bg-base", "dsw-alias-bg-layer-1", "dsw-alias-bg-layer-2", "dsw-alias-bg-layer-3", "dsw-alias-bg-mask-1",
            "dsw-specific-sidebar-fill", "dsw-specific-bubble", "dsw-specific-input-major", "dsw-specific-selector",
            "dsw-alias-markdown-code-block", "dsw-alias-markdown-code-block-banner", "dsw-alias-markdown-inline-code",
            "dsw-alias-label-primary", "dsw-alias-label-secondary", "dsw-alias-label-tertiary", "dsw-alias-label-caption",
            "dsw-alias-label-on-color", "dsw-alias-label-primary-bluish", "dsw-alias-label-deep-diving",
            "dsw-alias-label-deep-diving-shimmer", "dsw-alias-link",
            "dsw-alias-border-l1", "dsw-alias-border-l2", "dsw-alias-border-l3", "dsw-alias-border-l4",
            "dsw-alias-interactive-bg-hover", "dsw-alias-interactive-bg-active", "dsw-alias-interactive-bg-hover-solid",
            "dsw-alias-button-primary-fill", "dsw-alias-button-primary-hover", "dsw-alias-button-elevated-fill",
            "dsw-alias-button-floating-hover", "dsw-alias-button-info-fill", "dsw-alias-button-info-hover",
            "dsw-alias-state-business-primary", "dsw-alias-state-business-tertiary", "dsw-alias-state-success-primary",
            "dsw-alias-state-warn-primary", "dsw-alias-state-warn-secondary", "dsw-alias-state-warn-tertiary",
            "dsw-alias-state-error-primary", "dsw-alias-state-done-primary",
            "dsw-alias-scrollbar-bg-l1", "dsw-alias-scrollbar-bg-l2", "dsw-alias-scrollbar-hover-l1", "dsw-alias-scrollbar-hover-l2",
            "dsw-alias-toast-bg", "dsw-elevation-soft", "dsw-elevation-prominent",
        ];

        string[] missingLight = [.. required.Where(k => !lightKeys.Contains(k))];
        Assert.True(missingLight.Length == 0, "Light 缺少键：" + string.Join(", ", missingLight));

        // Metrics.axaml：圆角 / 阴影 / 字号默认值。
        string metrics = File.ReadAllText(Path.Combine(Root, "src/HmiBuilder/Styles/Metrics.axaml"));
        foreach (string key in new[]
        {
            "dsw-radius-xs", "dsw-radius-sm", "dsw-radius-md", "dsw-radius-lg", "dsw-radius-xl", "dsw-radius-panel",
            "dsw-shadow-lv1", "dsw-shadow-lv2", "dsw-shadow-lv3",
            "dsh-content-font-size", "dsh-body-line-height", "dsh-secondary-font-size", "dsh-secondary-line-height", "dsh-code-font-size",
        })
        {
            Assert.Contains($"x:Key=\"{key}\"", metrics, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void StyleClasses_UsedByViews_AreAllDefinedInStyles()
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in SourceFiles("src/HmiBuilder/Views", "*.axaml").Concat(SourceFiles("src/HmiBuilder/Controls", "*.cs")))
        {
            string text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"Classes=""([^""]+)"""))
            {
                foreach (string token in m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    used.Add(token);
                }
            }

            foreach (Match m in Regex.Matches(text, @"Classes\.([A-Za-z][A-Za-z0-9_-]*)="))
            {
                used.Add(m.Groups[1].Value);
            }
        }

        var defined = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in SourceFiles("src/HmiBuilder/Styles", "*.axaml"))
        {
            string text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"Selector=""[^""]*"""))
            {
                foreach (Match c in Regex.Matches(m.Value, @"\.([A-Za-z][A-Za-z0-9_-]*)"))
                {
                    defined.Add(c.Groups[1].Value);
                }
            }
        }

        string[] undefined = [.. used.Where(c => !defined.Contains(c)).OrderBy(c => c, StringComparer.Ordinal)];
        Assert.True(undefined.Length == 0, "视图中使用了样式表未定义的 class：" + string.Join(", ", undefined));
        Assert.Contains("input-card", defined);
        Assert.Contains("bubble", defined);
        Assert.Contains("approval-card", defined);
        Assert.Contains("proc-row", defined);
        Assert.Contains("send", defined);
        Assert.Contains("round-icon", defined);
        Assert.Contains("menu-surface", defined);
    }

    [Fact]
    public void ViewAxaml_DoesNotUseStaticResourceForThemeColors()
    {
        var violations = new List<string>();
        foreach (string file in SourceFiles("src/HmiBuilder/Views", "*.axaml"))
        {
            string text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"\{StaticResource\s+([^}]+)\}"))
            {
                string key = m.Groups[1].Value.Trim();
                if (key.StartsWith("dsw-", StringComparison.Ordinal) || key.StartsWith("dsh-", StringComparison.Ordinal))
                {
                    violations.Add($"{Relative(file)} → {key}");
                }
            }
        }

        Assert.True(violations.Count == 0, "主题色必须 DynamicResource：" + string.Join("; ", violations));
    }

    [Fact]
    public void SourceCode_NoNetworkOutsideDeepSeekBackend_AndNoProcessLaunch()
    {
        // 需求变更（真实 DeepSeek 对话）：允许 src/HmiBuilder.Core/DeepSeek 内使用网络 API（通过 MAF/OpenAI 客户端）；
        // 其余源码仍禁止网络 API；进程启动 API 全仓库禁止。
        string[] networkTokens = ["System.Net", "HttpClient", "TcpListener", "HttpListener", "WebSocket", "Socket(", "Dns."];
        string[] processTokens = ["Process.Start"];
        var violations = new List<string>();
        foreach (string file in SourceFiles("src", "*.cs"))
        {
            string rel = Relative(file);
            string text = File.ReadAllText(file);
            bool isDeepSeekBackend = rel.StartsWith("src/HmiBuilder.Core/DeepSeek/", StringComparison.Ordinal);
            // 编译流水线（装配引擎）需启动 dotnet 进程，豁免 Process.Start。
            bool isCompilationPipeline = rel == "src/HmiBuilder.Core/Hmi/Assembly/CompilationPipeline.cs";
            foreach (string token in processTokens)
            {
                if (text.Contains(token, StringComparison.Ordinal) && !isCompilationPipeline)
                {
                    violations.Add($"{rel} → {token}");
                }
            }

            if (!isDeepSeekBackend)
            {
                foreach (string token in networkTokens)
                {
                    if (text.Contains(token, StringComparison.Ordinal))
                    {
                        violations.Add($"{rel} → {token}");
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, "出现越界的网络 / 进程启动 API：" + string.Join("; ", violations));

        foreach (string csproj in SourceFiles("src", "*.csproj"))
        {
            string text = File.ReadAllText(csproj);
            Assert.DoesNotContain("Avalonia.Diagnostics", text, StringComparison.Ordinal);
            Assert.DoesNotContain("ReactiveUI", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ContractShape_InterfaceMethods_Events_Enums_Dtos_MatchPrd()
    {
        // —— IHarnessBackend：12 方法 + 参数名 ——
        var expectedMethods = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["GetBootstrapAsync"] = ["ct"],
            ["ListSessionsAsync"] = ["workspaceId", "ct"],
            ["CreateSessionAsync"] = ["workspaceId", "title", "ct"],
            ["GetSessionAsync"] = ["sessionId", "ct"],
            ["RenameSessionAsync"] = ["sessionId", "title", "ct"],
            ["DeleteSessionAsync"] = ["sessionId", "ct"],
            ["SendMessageAsync"] = ["sessionId", "text", "modelId", "ct"],
            ["SubscribeEventsAsync"] = ["sessionId", "turnId", "ct"],
            ["StopTurnAsync"] = ["turnId", "ct"],
            ["ResolveApprovalAsync"] = ["turnId", "approvalId", "decision", "ct"],
            ["GetSettingsAsync"] = ["ct"],
            ["UpdateSettingsAsync"] = ["patch", "ct"],
        };

        MethodInfo[] methods = [.. typeof(IHarnessBackend).GetMethods()];
        Assert.Equal(expectedMethods.Count, methods.Length);
        foreach ((string name, string[] parameters) in expectedMethods)
        {
            MethodInfo method = Assert.Single(methods, m => m.Name == name);
            string[] actualParameters = [.. method.GetParameters().Select(p => p.Name!)];
            Assert.Equal(parameters, actualParameters);
            Assert.Equal("ct", method.GetParameters()[^1].Name);
            Assert.True(method.GetParameters()[^1].IsOptional, $"{name} 的 ct 应为可选参数");
            Assert.True(method.GetParameters()[^1].HasDefaultValue, $"{name} 的 ct 应有默认值");
        }

        Assert.Equal(typeof(Task<BootstrapDto>), methods.Single(m => m.Name == "GetBootstrapAsync").ReturnType);
        Assert.Equal(typeof(Task<SettingsDto>), methods.Single(m => m.Name == "UpdateSettingsAsync").ReturnType);
        Assert.Equal(typeof(Task<IReadOnlyList<SessionDto>>), methods.Single(m => m.Name == "ListSessionsAsync").ReturnType);
        Assert.Equal(typeof(Task<SessionDetailDto>), methods.Single(m => m.Name == "GetSessionAsync").ReturnType);

        // —— 11 类事件与 Type 字符串 ——
        var expectedEvents = new (Type Clr, string Wire)[]
        {
            (typeof(TurnStartEvent), "turn.start"),
            (typeof(ReasoningStartEvent), "reasoning.start"),
            (typeof(ReasoningDeltaEvent), "reasoning.delta"),
            (typeof(TextDeltaEvent), "text.delta"),
            (typeof(ToolStartEvent), "tool.start"),
            (typeof(ToolDeltaEvent), "tool.delta"),
            (typeof(ToolEndEvent), "tool.end"),
            (typeof(ApprovalRequestEvent), "approval.request"),
            (typeof(ApprovalResolvedEvent), "approval.resolved"),
            (typeof(TurnEndEvent), "turn.end"),
            (typeof(ErrorEvent), "error"),
        };
        BackendEvent[] instances =
        [
            new TurnStartEvent("t", "n"), new ReasoningStartEvent("n"), new ReasoningDeltaEvent("n", "x"),
            new TextDeltaEvent("n", "x"), new ToolStartEvent("n", new ToolInfoDto("read_file", "读取文件", "a")),
            new ToolDeltaEvent("n", "x"), new ToolEndEvent("n", NodeStatus.Done, "out"),
            new ApprovalRequestEvent("n", new ApprovalDto("a", "h", null, "c", ApprovalRisk.Warn, null)),
            new ApprovalResolvedEvent("n", "a", ApprovalDecision.Allow), new TurnEndEvent("t", TurnEndStatus.Done, 0),
            new ErrorEvent(null, "TurnError", "m"),
        ];
        Assert.Equal(expectedEvents.Length, instances.Length);
        foreach ((Type clr, string wire) in expectedEvents)
        {
            BackendEvent instance = Assert.Single(instances, e => e.GetType() == clr);
            Assert.Equal(wire, instance.Type);
            Assert.True(clr.IsSealed, $"{clr.Name} 应为 sealed");
            Assert.Equal(typeof(BackendEvent), clr.BaseType);
        }

        // —— 8 个枚举 ——
        Assert.Equal(["Idle", "Running"], Enum.GetNames<SessionStatus>());
        Assert.Equal(["User", "Assistant"], Enum.GetNames<NodeRole>());
        Assert.Equal(["Text", "Reasoning", "Tool", "Approval", "Error"], Enum.GetNames<NodeKind>());
        Assert.Equal(["Running", "Done", "Error"], Enum.GetNames<NodeStatus>());
        Assert.Equal(["Normal", "Warn"], Enum.GetNames<ApprovalRisk>());
        Assert.Equal(["Allow", "AllowOnce", "Deny"], Enum.GetNames<ApprovalDecision>());
        Assert.Equal(["Done", "Stopped", "Error"], Enum.GetNames<TurnEndStatus>());
        Assert.Equal(["Light", "Dark", "System"], Enum.GetNames<ThemeMode>());

        // —— DTO 形状（位置参数名）——
        Assert.Equal(["Theme", "ContentFontSize", "ModelId"], Parameters<SettingsDto>());
        Assert.Equal(["Theme", "ContentFontSize", "ModelId"], Parameters<SettingsPatch>());
        Assert.Equal(["Id", "Title", "WorkspaceId", "Status", "UpdatedAt"], Parameters<SessionDto>());
        Assert.Equal(["ApprovalId", "Headline", "Description", "Command", "Risk", "Decision"], Parameters<ApprovalDto>());
        Assert.Equal(["TurnId", "UserNode"], Parameters<TurnHandleDto>());
        Assert.Equal(["Session", "Nodes"], Parameters<SessionDetailDto>());
        Assert.Equal(["UserName", "Workspaces", "Models", "Settings", "ActiveWorkspaceId"], Parameters<BootstrapDto>());
        Assert.Equal(["Title", "Message", "Code"], Parameters<ErrorInfoDto>());
        Assert.Equal(["NodeId", "Code", "Message"], Parameters<ErrorEvent>());
        Assert.Equal(["TurnId", "Status", "DurationMs", "Usage"], Parameters<TurnEndEvent>());
    }

    private static HashSet<string> KeysOf(XElement dictionary, XNamespace x)
    {
        return [.. dictionary.Elements().Select(e => (string?)e.Attribute(x + "Key")).Where(k => k is not null).Select(k => k!)];
    }

    private static string[] Parameters<T>()
    {
        ConstructorInfo ctor = Assert.Single(typeof(T).GetConstructors());
        return [.. ctor.GetParameters().Select(p => p.Name!)];
    }
}
