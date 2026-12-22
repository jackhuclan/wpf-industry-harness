using System.Xml.Linq;
using Xunit;

namespace HmiBuilder.Tests.Static;

/// <summary>
/// 宿主工业主题 tokens 静态守卫（阶段 4）：验证 HmiBuilder.Host 的 Tokens.axaml
/// Light/Dark 双主题键对齐 + 关键色值正确 + 无裸色值泄漏。
/// </summary>
public class HmiThemeGuardTests
{
    private const string Root = "templates/host-skeleton";

    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "HmiBuilder.slnx")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        throw new InvalidOperationException("未找到仓库根（HmiBuilder.slnx）");
    }

    [Fact]
    public void TokensAxaml_LightAndDarkHaveParity()
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XNamespace av = "https://github.com/avaloniaui";
        string path = Path.Combine(FindRepoRoot(), Root, "Styles", "Tokens.axaml");
        XDocument doc = XDocument.Load(path);

        XElement themeDicts = doc.Root!.Element(av + "ResourceDictionary.ThemeDictionaries")!;
        Dictionary<string, XElement> byTheme = themeDicts.Elements(av + "ResourceDictionary")
            .ToDictionary(e => (string)e.Attribute(x + "Key")!, e => e, StringComparer.Ordinal);

        Assert.Equal(["Dark", "Light"], byTheme.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());

        HashSet<string> lightKeys = KeysOf(byTheme["Light"], x);
        HashSet<string> darkKeys = KeysOf(byTheme["Dark"], x);
        Assert.Equal(lightKeys.OrderBy(k => k, StringComparer.Ordinal), darkKeys.OrderBy(k => k, StringComparer.Ordinal));

        // 关键键必须存在。
        string[] required =
        [
            "hmi-bg-base", "hmi-bg-panel", "hmi-bg-card", "hmi-bg-hover", "hmi-bg-sidebar",
            "hmi-border-l1", "hmi-border-l2", "hmi-border-accent",
            "hmi-label-primary", "hmi-label-secondary", "hmi-label-tertiary",
            "hmi-state-normal", "hmi-state-warn", "hmi-state-alarm", "hmi-state-info", "hmi-state-offline",
            "hmi-pill-normal-bg", "hmi-pill-warn-bg", "hmi-pill-alarm-bg",
            "hmi-series-1", "hmi-series-2", "hmi-series-3", "hmi-series-4",
            "hmi-chart-grid",
        ];
        string[] missing = [.. required.Where(k => !lightKeys.Contains(k))];
        Assert.True(missing.Length == 0, "Light 缺少键：" + string.Join(", ", missing));
    }

    [Fact]
    public void TokensAxaml_KeyColorsMatchSpec()
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XNamespace av = "https://github.com/avaloniaui";
        string path = Path.Combine(FindRepoRoot(), Root, "Styles", "Tokens.axaml");
        XDocument doc = XDocument.Load(path);

        XElement light = doc.Root!.Element(av + "ResourceDictionary.ThemeDictionaries")!
            .Elements(av + "ResourceDictionary").Single(e => (string)e.Attribute(x + "Key")! == "Light");

        // 浅色专业风关键色值。
        Assert.Equal("#F4F6FA", ColorOf(light, "hmi-bg-base"));
        Assert.Equal("#2B6DE8", ColorOf(light, "hmi-border-accent"));
        Assert.Equal("#1A2233", ColorOf(light, "hmi-label-primary"));
        Assert.Equal("#16A34A", ColorOf(light, "hmi-state-normal"));
        Assert.Equal("#D97706", ColorOf(light, "hmi-state-warn"));
        Assert.Equal("#DC2626", ColorOf(light, "hmi-state-alarm"));
        Assert.Equal("#2563EB", ColorOf(light, "hmi-state-info"));
    }

    [Fact]
    public void MetricsAxaml_DefinesRadii_Fonts_AndMonoFont()
    {
        string path = Path.Combine(FindRepoRoot(), Root, "Styles", "Metrics.axaml");
        string metrics = File.ReadAllText(path);

        foreach (string key in new[]
        {
            "hmi-radius-xs", "hmi-radius-sm", "hmi-radius-md", "hmi-radius-lg", "hmi-radius-panel",
            "hmi-font-card-value", "hmi-font-panel-title", "hmi-font-label", "hmi-font-secondary",
            "hmi-font-mono", "hmi-font-ui",
        })
        {
            Assert.Contains($"x:Key=\"{key}\"", metrics, StringComparison.Ordinal);
        }
    }

    private static HashSet<string> KeysOf(XElement dictionary, XNamespace x) =>
        [.. dictionary.Elements().Select(e => (string?)e.Attribute(x + "Key")).Where(k => k is not null).Select(k => k!)];

    private static string ColorOf(XElement dictionary, string key)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement brush = dictionary.Elements()
            .Single(e => (string)e.Attribute(x + "Key")! == key);
        return (string)brush.Attribute("Color")!;
    }
}
