using HmiBuilder.Core.Hmi.Skills;
using HmiBuilder.Core.Skills;
using Xunit;

namespace HmiBuilder.Tests.Core;

/// <summary>
/// 技能管理能力单元测试：覆盖 frontmatter 解析、校验、发现（含无效跳过）、
/// 统一目录（含代码型技能合并）、动态增删改与目录不存在等场景。
/// </summary>
public class SkillCatalogTests
{
    // ==================== SkillFrontMatterParser ====================

    [Fact]
    public void Parser_ExtractsNameAndDescription_FromWellFormedFrontMatter()
    {
        const string content = """
            ---
            name: grilling
            description: "Stress-test a plan with relentless questions."
            ---

            Ask the user questions...
            """;

        SkillFrontMatter fm = SkillFrontMatterParser.Parse(content);

        Assert.Equal("grilling", fm.Name);
        Assert.Equal("Stress-test a plan with relentless questions.", fm.Description);
        Assert.Contains("Ask the user questions", fm.Body);
    }

    [Fact]
    public void Parser_StripsSingleQuotes_AndTrimsWhitespace()
    {
        const string content = """
            ---
            name: 'my-skill'
            description: ' A short description. '
            ---
            body
            """;

        SkillFrontMatter fm = SkillFrontMatterParser.Parse(content);

        Assert.Equal("my-skill", fm.Name);
        Assert.Equal("A short description.", fm.Description);
    }

    [Fact]
    public void Parser_ReturnsEmptyFields_WhenNoFrontMatter()
    {
        const string content = "just some markdown\nwithout frontmatter";

        SkillFrontMatter fm = SkillFrontMatterParser.Parse(content);

        Assert.Null(fm.Name);
        Assert.Null(fm.Description);
        Assert.Equal(content, fm.Body);
    }

    [Fact]
    public void Parser_ReturnsEmptyFields_WhenOnlyOpeningDelimiter()
    {
        const string content = "---\nname: orphan\nno closing delimiter";

        SkillFrontMatter fm = SkillFrontMatterParser.Parse(content);

        Assert.Null(fm.Name);
        Assert.Null(fm.Description);
    }

    [Fact]
    public void Parser_IgnoresUnknownFields_AndHandlesCrlf()
    {
        const string content = "---\r\nname: test\r\nversion: 1.0\r\n---\r\nbody\r\n";

        SkillFrontMatter fm = SkillFrontMatterParser.Parse(content);

        Assert.Equal("test", fm.Name);
        Assert.Null(fm.Description);
        Assert.Equal("body", fm.Body);
    }

    // ==================== SkillValidator ====================

    [Theory]
    [InlineData("grilling")]
    [InlineData("ui-ux-pro-max")]
    [InlineData("hmi.skill.scada")]
    public void Validator_AcceptsValidKebabCaseNames(string name)
    {
        Assert.True(SkillValidator.ValidateName(name).IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Bad Name")]
    [InlineData("UPPER")]
    [InlineData("skill_name")]
    public void Validator_RejectsInvalidNames(string? name)
    {
        Assert.False(SkillValidator.ValidateName(name).IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validator_RejectsMissingDescription(string? description)
    {
        Assert.False(SkillValidator.ValidateDescription(description).IsValid);
    }

    [Fact]
    public void Validator_Validate_AggregatesBothProblems()
    {
        SkillValidationResult result = SkillValidator.Validate(null, null);

        Assert.False(result.IsValid);
        Assert.Equal(2, result.Problems.Count);
    }

    // ==================== SkillDiscoverer ====================

    [Fact]
    public void Discoverer_LoadsAllValidSkills_FromDirectory()
    {
        using TempDir root = TempDir.Create();
        root.WriteSkill("grilling", "Stress-test a plan.");
        root.WriteSkill("ui-ux-pro-max", "Design intelligence.");

        SkillDiscoveryResult result = new SkillDiscoverer().Discover(root.Path);

        Assert.Equal(2, result.Skills.Count);
        Assert.Empty(result.Errors);
        Assert.Contains(result.Skills, s => s.Name == "grilling");
        Assert.Contains(result.Skills, s => s.Name == "ui-ux-pro-max");
    }

    [Fact]
    public void Discoverer_SkipsSkillWithoutEntryFile_AndRecordsError()
    {
        using TempDir root = TempDir.Create();
        root.WriteSkill("valid-skill", "desc");
        Directory.CreateDirectory(Path.Combine(root.Path, "empty-dir")); // 无 SKILL.md

        SkillDiscoveryResult result = new SkillDiscoverer().Discover(root.Path);

        Assert.Single(result.Skills);
        Assert.Equal("valid-skill", result.Skills[0].Name);
        SkillDiscoveryError error = Assert.Single(result.Errors);
        Assert.Contains("empty-dir", error.Path);
        Assert.Contains("SKILL.md", error.Reason);
    }

    [Fact]
    public void Discoverer_SkipsSkillWithInvalidMetadata_AndRecordsError()
    {
        using TempDir root = TempDir.Create();
        root.WriteSkill("valid-skill", "desc");
        root.WriteSkill("Bad Name", "this name is invalid"); // 非法技能名

        SkillDiscoveryResult result = new SkillDiscoverer().Discover(root.Path);

        Assert.Single(result.Skills);
        Assert.Equal("valid-skill", result.Skills[0].Name);
        Assert.Single(result.Errors);
        Assert.Contains("非法字符", result.Errors[0].Reason);
    }

    [Fact]
    public void Discoverer_SkipsSkillWithMissingDescription()
    {
        using TempDir root = TempDir.Create();
        // frontmatter 只有 name、没有 description。
        Directory.CreateDirectory(Path.Combine(root.Path, "no-desc"));
        File.WriteAllText(Path.Combine(root.Path, "no-desc", "SKILL.md"), "---\nname: no-desc\n---\nbody");

        SkillDiscoveryResult result = new SkillDiscoverer().Discover(root.Path);

        Assert.Empty(result.Skills);
        Assert.Single(result.Errors);
        Assert.Contains("描述缺失", result.Errors[0].Reason);
    }

    [Fact]
    public void Discoverer_ReturnsEmptyResult_WhenDirectoryDoesNotExist()
    {
        SkillDiscoveryResult result = new SkillDiscoverer().Discover(
            Path.Combine(Path.GetTempPath(), "definitely-not-exists-" + Guid.NewGuid().ToString("N")));

        Assert.Empty(result.Skills);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Discoverer_SortsSkillsByName_Stably()
    {
        using TempDir root = TempDir.Create();
        root.WriteSkill("zebra", "z");
        root.WriteSkill("alpha", "a");
        root.WriteSkill("middle", "m");

        SkillDiscoveryResult result = new SkillDiscoverer().Discover(root.Path);

        Assert.Equal(["alpha", "middle", "zebra"], result.Skills.Select(s => s.Name).ToArray());
    }

    // ==================== SkillCatalog ====================

    [Fact]
    public void Catalog_MergesDefinitionAndCodedSkills()
    {
        using TempDir root = TempDir.Create();
        root.WriteSkill("grilling", "Stress-test a plan.");
        SkillDiscoveryResult discovery = new SkillDiscoverer().Discover(root.Path);

        var catalog = new SkillCatalog(discovery.Skills, [new ScadaSkill()]);

        Assert.Equal(2, catalog.Count);
        Assert.NotNull(catalog.Find("grilling"));
        Assert.NotNull(catalog.Find("hmi.skill.scada"));
    }

    [Fact]
    public void Catalog_Find_IsCaseInsensitive_AndReturnsNullWhenMissing()
    {
        using TempDir root = TempDir.Create();
        root.WriteSkill("grilling", "desc");
        SkillDiscoveryResult discovery = new SkillDiscoverer().Discover(root.Path);

        var catalog = new SkillCatalog(discovery.Skills);

        Assert.NotNull(catalog.Find("GRILLING"));
        Assert.Null(catalog.Find("missing-skill"));
    }

    [Fact]
    public void Catalog_Search_MatchesNameAndDescription_WithNameHigherPriority()
    {
        using TempDir root = TempDir.Create();
        root.WriteSkill("grilling", "interview the user");
        root.WriteSkill("ui-ux-pro-max", "design intelligence for interfaces");
        SkillDiscoveryResult discovery = new SkillDiscoverer().Discover(root.Path);

        var catalog = new SkillCatalog(discovery.Skills);

        // 「design」只命中 ui-ux-pro-max 的描述。
        IReadOnlyList<SkillMetadata> byDesc = catalog.Search(["design"]);
        Assert.Single(byDesc);
        Assert.Equal("ui-ux-pro-max", byDesc[0].Name);

        // 「grilling」同时命中 grilling 的名称（权重高），排最前。
        IReadOnlyList<SkillMetadata> byName = catalog.Search(["grilling"]);
        Assert.Equal("grilling", byName[0].Name);
    }

    [Fact]
    public void Catalog_Search_ReturnsAll_WhenNoKeywords()
    {
        using TempDir root = TempDir.Create();
        root.WriteSkill("grilling", "interview");
        SkillDiscoveryResult discovery = new SkillDiscoverer().Discover(root.Path);

        var catalog = new SkillCatalog(discovery.Skills);

        Assert.Equal(catalog.Count, catalog.Search([]).Count);
        Assert.Equal(catalog.Count, catalog.Search(null).Count);
    }

    [Fact]
    public void Catalog_BySource_SeparatesDefinitionAndCoded()
    {
        using TempDir root = TempDir.Create();
        root.WriteSkill("grilling", "interview");
        SkillDiscoveryResult discovery = new SkillDiscoverer().Discover(root.Path);

        var catalog = new SkillCatalog(discovery.Skills, [new ScadaSkill()]);

        Assert.Single(catalog.BySource(SkillSource.Definition));
        Assert.Single(catalog.BySource(SkillSource.Coded));
    }

    [Fact]
    public void Catalog_DeduplicatesByName_DefinitionWins()
    {
        using TempDir root = TempDir.Create();
        root.WriteSkill("hmi.skill.scada", "from directory definition");
        SkillDiscoveryResult discovery = new SkillDiscoverer().Discover(root.Path);

        var catalog = new SkillCatalog(discovery.Skills, [new ScadaSkill()]);

        // 目录定义型与代码型同名，去重后仅保留定义型。
        Assert.Single(catalog.All);
        Assert.Equal(SkillSource.Definition, catalog.All[0].Source);
    }

    // ==================== 动态增删改（目录变更） ====================

    [Fact]
    public void Discoverer_ReflectsAddedSkill_OnRescan()
    {
        using TempDir root = TempDir.Create();
        root.WriteSkill("grilling", "interview");
        var discoverer = new SkillDiscoverer();

        Assert.Single(discoverer.Discover(root.Path).Skills);

        root.WriteSkill("new-skill", "added later"); // 新增技能，无需改任何代码。

        Assert.Equal(2, discoverer.Discover(root.Path).Skills.Count);
    }

    [Fact]
    public void Discoverer_ReflectsRemovedSkill_OnRescan()
    {
        using TempDir root = TempDir.Create();
        root.WriteSkill("grilling", "interview");
        root.WriteSkill("to-be-removed", "will be deleted");
        var discoverer = new SkillDiscoverer();

        Assert.Equal(2, discoverer.Discover(root.Path).Skills.Count);

        Directory.Delete(Path.Combine(root.Path, "to-be-removed"), recursive: true); // 删除技能。

        SkillDiscoveryResult result = discoverer.Discover(root.Path);
        Assert.Single(result.Skills);
        Assert.Equal("grilling", result.Skills[0].Name);
    }

    [Fact]
    public void Discoverer_ReflectsUpdatedDescription_OnRescan()
    {
        using TempDir root = TempDir.Create();
        root.WriteSkill("grilling", "old description");
        var discoverer = new SkillDiscoverer();

        Assert.Equal("old description", discoverer.Discover(root.Path).Skills[0].Description);

        root.WriteSkill("grilling", "new description"); // 更新描述。

        Assert.Equal("new description", discoverer.Discover(root.Path).Skills[0].Description);
    }

    // ==================== 测试辅助 ====================

    /// <summary>临时目录：测试结束自动递归删除，避免污染磁盘。</summary>
    private sealed class TempDir : IDisposable
    {
        private TempDir(string path) => Path = path;

        public string Path { get; }

        public static TempDir Create()
        {
            string path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "SkillCatalogTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return new TempDir(path);
        }

        /// <summary>写入一个技能子目录（含合法 frontmatter 的 SKILL.md）。</summary>
        public void WriteSkill(string name, string description)
        {
            string dir = System.IO.Path.Combine(Path, name);
            Directory.CreateDirectory(dir);
            string content = $"---\nname: {name}\ndescription: \"{description}\"\n---\n\nbody of {name}\n";
            File.WriteAllText(System.IO.Path.Combine(dir, "SKILL.md"), content);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                {
                    Directory.Delete(Path, recursive: true);
                }
            }
            catch (IOException)
            {
                // 清理失败不影响测试结论（临时目录由系统回收）。
            }
        }
    }
}
