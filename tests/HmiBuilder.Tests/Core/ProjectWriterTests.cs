using HmiBuilder.Core.Hmi.Assembly;
using Xunit;

namespace HmiBuilder.Tests.Core;

/// <summary>项目落盘器测试：验证「生成项目真正落盘」的完整性与异常处理。</summary>
public class ProjectWriterTests
{
    private static AssemblySpec CreateSpec() => new()
    {
        AppName = "PumpScada",
        Plugins = [new PluginSpec { PluginId = "hmi.driver.modbus-tcp", Parameters = new Dictionary<string, string> { ["host"] = "192.168.1.10" } }],
    };

    [Fact]
    public void Write_CreatesDirectory_AndFiles()
    {
        string repo = Directory.CreateTempSubdirectory("repo").FullName;
        try
        {
            var writer = new ProjectWriter();
            string code = AssemblyCodeGenerator.Generate(CreateSpec());

            ProjectWriteResult result = writer.Write(repo, CreateSpec(), code);

            string expectedDir = Path.Combine(repo, "projects", "PumpScada");
            Assert.Equal(expectedDir, result.ProjectDirectory);
            Assert.True(Directory.Exists(expectedDir), "项目目录未创建");

            // 三个文件：.csproj + AppAssembly.cs + assembly-spec.json
            Assert.Equal(3, result.FileCount);
            Assert.Contains(result.Files, f => f.RelativePath == "PumpScada.csproj");
            Assert.Contains(result.Files, f => f.RelativePath == "AppAssembly.cs");
            Assert.Contains(result.Files, f => f.RelativePath == "assembly-spec.json");

            // 文件在磁盘上真实可访问。
            foreach (WrittenFile file in result.Files)
            {
                Assert.True(File.Exists(file.AbsolutePath), $"文件未落盘：{file.AbsolutePath}");
                Assert.Equal(file.Bytes, new FileInfo(file.AbsolutePath).Length);
            }
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    [Fact]
    public void Write_AutoCreatesNestedProjectDirectory_WhenNotExist()
    {
        string repo = Directory.CreateTempSubdirectory("repo").FullName;
        try
        {
            var writer = new ProjectWriter();
            string code = AssemblyCodeGenerator.Generate(CreateSpec());

            ProjectWriteResult result = writer.Write(repo, CreateSpec(), code);

            Assert.True(Directory.Exists(result.ProjectDirectory), "目录未自动创建");
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    [Fact]
    public void Write_FileExists_ThrowsByDefault()
    {
        string repo = Directory.CreateTempSubdirectory("repo").FullName;
        try
        {
            var writer = new ProjectWriter();
            string code = AssemblyCodeGenerator.Generate(CreateSpec());

            // 第一次写入成功。
            writer.Write(repo, CreateSpec(), code);

            // 第二次写入：文件已存在，默认策略 Throw。
            ProjectWriteException ex = Assert.Throws<ProjectWriteException>(
                () => writer.Write(repo, CreateSpec(), code));
            Assert.Equal(ProjectWriteErrorCode.FileExists, ex.Code);
            Assert.EndsWith("PumpScada.csproj", ex.FilePath, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    [Fact]
    public void Write_OverwritePolicy_ReplacesExistingFile()
    {
        string repo = Directory.CreateTempSubdirectory("repo").FullName;
        try
        {
            var writer = new ProjectWriter(new ProjectWriteOptions(OnConflict: ProjectWriteConflict.Overwrite));
            string code = AssemblyCodeGenerator.Generate(CreateSpec());

            writer.Write(repo, CreateSpec(), code);

            // 覆盖策略下第二次写入不抛异常。
            ProjectWriteResult result = writer.Write(repo, CreateSpec(), code);
            Assert.Equal(3, result.FileCount);
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    [Fact]
    public void Write_WrittenContent_IsCorrect()
    {
        string repo = Directory.CreateTempSubdirectory("repo").FullName;
        try
        {
            var writer = new ProjectWriter();
            string code = AssemblyCodeGenerator.Generate(CreateSpec());

            ProjectWriteResult result = writer.Write(repo, CreateSpec(), code);

            // 装配代码文件内容与生成器输出一致。
            WrittenFile assemblyFile = Assert.Single(result.Files, f => f.RelativePath == "AppAssembly.cs");
            Assert.Equal(code, File.ReadAllText(assemblyFile.AbsolutePath));

            // csproj 含项目名。
            WrittenFile csproj = Assert.Single(result.Files, f => f.RelativePath == "PumpScada.csproj");
            Assert.Contains("PumpScada", File.ReadAllText(csproj.AbsolutePath));

            // assembly-spec.json 含插件 id。
            WrittenFile specFile = Assert.Single(result.Files, f => f.RelativePath == "assembly-spec.json");
            Assert.Contains("hmi.driver.modbus-tcp", File.ReadAllText(specFile.AbsolutePath));
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }
}
