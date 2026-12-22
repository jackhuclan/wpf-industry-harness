using HmiBuilder.Core.Hmi.Assembly;
using Xunit;

namespace HmiBuilder.Tests.Core;

/// <summary>生成项目目录规则测试：验证 projects/{项目名称} 路径约定。</summary>
public class ProjectPathsTests
{
    [Fact]
    public void GetProjectDirectory_PlacesUnderProjectsRoot()
    {
        string dir = ProjectPaths.GetProjectDirectory("C:\\repo", "MyApp");

        Assert.Equal(Path.Combine("C:\\repo", "projects", "MyApp"), dir);
    }

    [Fact]
    public void GetProjectFilePath_UsesProjectNameAsCsprojName()
    {
        string file = ProjectPaths.GetProjectFilePath("C:\\repo", "PumpScada");

        Assert.Equal(Path.Combine("C:\\repo", "projects", "PumpScada", "PumpScada.csproj"), file);
    }

    [Fact]
    public void Sanitize_RemovesSpacesAndInvalidChars()
    {
        string file = ProjectPaths.GetProjectFilePath("C:\\repo", "SCADA 监控:Test");

        Assert.Equal(Path.Combine("C:\\repo", "projects", "SCADA监控Test", "SCADA监控Test.csproj"), file);
    }

    [Fact]
    public void Sanitize_EmptyName_FallsBackToGeneratedApp()
    {
        string dir = ProjectPaths.GetProjectDirectory("C:\\repo", "   ");

        Assert.Equal(Path.Combine("C:\\repo", "projects", "generated-app"), dir);
    }

    [Fact]
    public void GetOutputDirectory_PlacesUnderProjectOutputVersion()
    {
        string output = ProjectPaths.GetOutputDirectory("C:\\repo", "PumpScada", "1.0.0");

        Assert.Equal(Path.Combine("C:\\repo", "projects", "PumpScada", "output", "1.0.0"), output);
    }
}
