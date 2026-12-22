using DshUiClone.Core.Hmi.Assembly;
using Xunit;

namespace DshUiClone.Tests.Core;

/// <summary>客户项目打包器测试：验证模板复制 + 客户项目隔离 + 模板不被修改。</summary>
public class ProjectPackagerTests
{
    /// <summary>构造一个含模板的最小仓库结构。</summary>
    private static string CreateRepoWithTemplate()
    {
        string repo = Directory.CreateTempSubdirectory("repo").FullName;
        string templateDir = Path.Combine(repo, "templates", "host-skeleton");
        Directory.CreateDirectory(templateDir);
        File.WriteAllText(Path.Combine(templateDir, "Host.csproj"), "<Project />");
        File.WriteAllText(Path.Combine(templateDir, "Program.cs"), "// host");
        Directory.CreateDirectory(Path.Combine(templateDir, "Styles"));
        File.WriteAllText(Path.Combine(templateDir, "Styles", "Tokens.axaml"), "<ResourceDictionary />");
        // 模拟模板里残留的构建产物（应被跳过）。
        Directory.CreateDirectory(Path.Combine(templateDir, "bin", "Debug"));
        File.WriteAllText(Path.Combine(templateDir, "bin", "Debug", "junk.dll"), "junk");
        Directory.CreateDirectory(Path.Combine(templateDir, "obj"));
        File.WriteAllText(Path.Combine(templateDir, "obj", "junk.cache"), "junk");
        return repo;
    }

    [Fact]
    public void CopyTemplate_CopiesFiles_AndSkipsBinObj()
    {
        string repo = CreateRepoWithTemplate();
        try
        {
            var packager = new ProjectPackager();

            ProjectCopyResult result = packager.CopyTemplate(repo, "CustomerA");

            string expectedDir = Path.Combine(repo, "projects", "CustomerA");
            Assert.Equal(expectedDir, result.TargetDirectory);
            Assert.True(Directory.Exists(expectedDir), "客户项目目录未创建");

            // 复制了源文件（Host.csproj + Program.cs + Styles/Tokens.axaml），跳过 bin/obj。
            Assert.Contains(result.CopiedFiles, f => f.RelativePath.EndsWith("Host.csproj"));
            Assert.Contains(result.CopiedFiles, f => f.RelativePath.EndsWith("Program.cs"));
            Assert.Contains(result.CopiedFiles, f => f.RelativePath.EndsWith("Tokens.axaml"));
            Assert.DoesNotContain(result.CopiedFiles, f => f.RelativePath.Contains("bin"));
            Assert.DoesNotContain(result.CopiedFiles, f => f.RelativePath.Contains("obj"));
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    [Fact]
    public void CopyTemplate_DoesNotModifyOriginalTemplate()
    {
        string repo = CreateRepoWithTemplate();
        try
        {
            string templateHostCsproj = Path.Combine(repo, "templates", "host-skeleton", "Host.csproj");
            string originalContent = File.ReadAllText(templateHostCsproj);

            var packager = new ProjectPackager();
            packager.CopyTemplate(repo, "CustomerA");

            // 模板原始文件未被修改。
            Assert.Equal(originalContent, File.ReadAllText(templateHostCsproj));
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    [Fact]
    public void CopyTemplate_TwoCustomers_AreIsolated()
    {
        string repo = CreateRepoWithTemplate();
        try
        {
            var packager = new ProjectPackager();

            packager.CopyTemplate(repo, "CustomerA");
            packager.CopyTemplate(repo, "CustomerB");

            string dirA = Path.Combine(repo, "projects", "CustomerA");
            string dirB = Path.Combine(repo, "projects", "CustomerB");
            Assert.True(Directory.Exists(dirA));
            Assert.True(Directory.Exists(dirB));

            // 修改 A，不影响 B。
            File.WriteAllText(Path.Combine(dirA, "Program.cs"), "// modified A");
            Assert.Equal("// host", File.ReadAllText(Path.Combine(dirB, "Program.cs")));
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    [Fact]
    public void CopyTemplate_ExistingDirectory_ThrowsByDefault()
    {
        string repo = CreateRepoWithTemplate();
        try
        {
            var packager = new ProjectPackager();
            packager.CopyTemplate(repo, "CustomerA");

            ProjectWriteException ex = Assert.Throws<ProjectWriteException>(
                () => packager.CopyTemplate(repo, "CustomerA"));
            Assert.Equal(ProjectWriteErrorCode.FileExists, ex.Code);
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    [Fact]
    public void CopyTemplate_OverwritePolicy_ReplacesDirectory()
    {
        string repo = CreateRepoWithTemplate();
        try
        {
            var packager = new ProjectPackager(new ProjectWriteOptions(OnConflict: ProjectWriteConflict.Overwrite));
            packager.CopyTemplate(repo, "CustomerA");

            // 在 A 里加一个额外文件，覆盖后应消失（目录被重建）。
            File.WriteAllText(Path.Combine(repo, "projects", "CustomerA", "extra.txt"), "x");

            packager.CopyTemplate(repo, "CustomerA");

            Assert.False(File.Exists(Path.Combine(repo, "projects", "CustomerA", "extra.txt")),
                "覆盖策略下旧文件未清除");
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    [Fact]
    public void CopyTemplate_MissingTemplate_Throws()
    {
        string repo = Directory.CreateTempSubdirectory("repo").FullName;
        try
        {
            var packager = new ProjectPackager();

            ProjectWriteException ex = Assert.Throws<ProjectWriteException>(
                () => packager.CopyTemplate(repo, "CustomerA"));
            Assert.Equal(ProjectWriteErrorCode.WriteFailed, ex.Code);
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }
}
