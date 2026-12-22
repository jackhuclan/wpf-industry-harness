using DshUiClone.Core.Hmi.Assembly;
using DshUiClone.Core.Hmi.Skills;
using DshUiClone.Core.Hmi.Templates;
using Xunit;

namespace DshUiClone.Tests.Core;

/// <summary>界面模板能力：契约 / 模板库 / manifest 往返 / 分类筛选 / 场景匹配 / AssemblySpec 兼容。</summary>
public class HmiTemplateTests
{
    private static TemplateManifest ScadaTemplate(string id = "hmi.template.scada-a") => new()
    {
        TemplateId = id,
        Category = HmiTemplateCategory.Scada,
        DisplayName = "监控大屏 A",
        Description = "实时监控大屏",
        ScreenshotPath = "screenshots/scada/001_a.jpg",
        SuitableScenes = ["scada", "监控", "大屏"],
    };

    private static TemplateManifest HmiTemplate(string id = "hmi.template.hmi-b") => new()
    {
        TemplateId = id,
        Category = HmiTemplateCategory.Hmi,
        DisplayName = "设备面板 B",
        Description = "设备控制面板",
        ScreenshotPath = "screenshots/hmi/002_b.jpg",
        SuitableScenes = ["hmi", "设备", "面板"],
    };

    private static TemplateManifest UiTemplate(string id = "hmi.template.ui-c") => new()
    {
        TemplateId = id,
        Category = HmiTemplateCategory.Ui,
        DisplayName = "数据看板 C",
        Description = "数据看板",
        ScreenshotPath = "screenshots/ui/003_c.jpg",
        SuitableScenes = ["ui", "看板", "数据"],
    };

    // —— TemplateManifest 序列化往返 ——

    [Fact]
    public void TemplateManifest_RoundTripsThroughJson()
    {
        TemplateManifest manifest = ScadaTemplate();
        string json = manifest.ToJson();
        TemplateManifest restored = TemplateManifest.FromJson(json);

        Assert.Equal(manifest.TemplateId, restored.TemplateId);
        Assert.Equal(manifest.Category, restored.Category);
        Assert.Equal(manifest.DisplayName, restored.DisplayName);
        Assert.Equal(manifest.ScreenshotPath, restored.ScreenshotPath);
        Assert.Equal(manifest.SuitableScenes, restored.SuitableScenes);
        Assert.Equal(manifest.ThemeRef, restored.ThemeRef);
    }

    [Fact]
    public void TemplateManifestLoader_LoadsTemplates_FromManifestJson()
    {
        var manifests = new[] { ScadaTemplate(), HmiTemplate(), UiTemplate() };
        string json = SerializeList(manifests);

        IReadOnlyList<IHmiTemplate> loaded = TemplateManifestLoader.LoadFromJson(json);

        Assert.Equal(3, loaded.Count);
        Assert.Contains(loaded, t => t.TemplateId == "hmi.template.scada-a");
    }

    [Fact]
    public void TemplateManifestLoader_Throws_OnEmptyOrInvalidJson()
    {
        Assert.Throws<InvalidOperationException>(() => TemplateManifestLoader.LoadFromJson("{}"));
        Assert.Throws<InvalidOperationException>(() => TemplateManifestLoader.LoadFromJson("not json"));
    }

    // —— HmiTemplateCatalog ——

    [Fact]
    public void Catalog_ByCategory_FiltersTemplates()
    {
        var catalog = new HmiTemplateCatalog(new IHmiTemplate[] { ScadaTemplate(), HmiTemplate(), UiTemplate() });

        Assert.Equal(3, catalog.Count);
        Assert.Single(catalog.ByCategory(HmiTemplateCategory.Scada));
        Assert.Single(catalog.ByCategory(HmiTemplateCategory.Hmi));
        Assert.Single(catalog.ByCategory(HmiTemplateCategory.Ui));
    }

    [Fact]
    public void Catalog_Find_ReturnsTemplate_ByCaseInsensitiveId()
    {
        var catalog = new HmiTemplateCatalog(new IHmiTemplate[] { ScadaTemplate() });

        Assert.NotNull(catalog.Find("HMI.TEMPLATE.SCADA-A"));
        Assert.Null(catalog.Find("hmi.template.unknown"));
    }

    [Fact]
    public void Catalog_MatchScenes_ReturnsMatchingTemplates_OrderedByHits()
    {
        var catalog = new HmiTemplateCatalog(new IHmiTemplate[] { ScadaTemplate(), HmiTemplate(), UiTemplate() });

        IReadOnlyList<IHmiTemplate> matched = catalog.MatchScenes(["监控", "大屏"]);

        Assert.NotEmpty(matched);
        Assert.Equal("hmi.template.scada-a", matched[0].TemplateId);
    }

    [Fact]
    public void Catalog_MatchScenes_EmptyKeywords_ReturnsAll()
    {
        var catalog = new HmiTemplateCatalog(new IHmiTemplate[] { ScadaTemplate(), HmiTemplate() });

        Assert.Equal(2, catalog.MatchScenes([]).Count);
    }

    [Fact]
    public void Catalog_ResolveOrDefault_FallsBackToDefault_WhenUnknown()
    {
        var catalog = new HmiTemplateCatalog(new IHmiTemplate[] { ScadaTemplate() });

        Assert.Equal("hmi.template.scada-a", catalog.ResolveOrDefault("hmi.template.scada-a"));
        Assert.Equal(HmiTemplateCatalog.DefaultTemplateId, catalog.ResolveOrDefault("hmi.template.unknown"));
        Assert.Equal(HmiTemplateCatalog.DefaultTemplateId, catalog.ResolveOrDefault(null));
    }

    // —— AssemblySpec 向后兼容 ——

    [Fact]
    public void AssemblySpec_DefaultTemplateId_IsEmpty_ForBackwardCompatibility()
    {
        var spec = new AssemblySpec { AppName = "App", Plugins = [] };

        Assert.Equal(string.Empty, spec.TemplateId);
    }

    [Fact]
    public void AssemblySpec_TemplateId_IsCarriedIntoGeneratedCode()
    {
        var spec = new AssemblySpec
        {
            AppName = "SCADA 监控",
            Plugins = [new PluginSpec { PluginId = "hmi.driver.modbus-tcp" }],
            TemplateId = "hmi.template.scada-a",
        };

        string code = AssemblyCodeGenerator.Generate(spec);

        Assert.Contains("hmi.template.scada-a", code);
        Assert.Contains("TemplateId", code);
    }

    // —— ScadaSkill 读取 template 答案 ——

    [Fact]
    public void ScadaSkill_BuildSpec_WritesTemplateId_FromAnswer()
    {
        var skill = new ScadaSkill();
        var answers = new Dictionary<string, string>
        {
            ["protocol"] = "Modbus TCP",
            ["device"] = "2 台 PLC",
            ["points"] = "温度",
            ["template"] = "hmi.template.scada-a",
        };

        AssemblySpec? spec = skill.BuildSpec(answers);

        Assert.NotNull(spec);
        Assert.Equal("hmi.template.scada-a", spec!.TemplateId);
    }

    [Fact]
    public void ScadaSkill_BuildSpec_NoTemplateAnswer_LeavesEmptyTemplateId()
    {
        var skill = new ScadaSkill();
        var answers = new Dictionary<string, string>
        {
            ["protocol"] = "Modbus TCP",
            ["device"] = "2 台 PLC",
            ["points"] = "温度",
        };

        AssemblySpec? spec = skill.BuildSpec(answers);

        Assert.NotNull(spec);
        Assert.Equal(string.Empty, spec!.TemplateId);
    }

    private static string SerializeList(IEnumerable<TemplateManifest> manifests) =>
        System.Text.Json.JsonSerializer.Serialize(
            new { templates = manifests.ToList() },
            new System.Text.Json.JsonSerializerOptions
            {
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
            });
}
