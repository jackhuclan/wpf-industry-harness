using HmiBuilder.Core.Hmi.Assembly;
using Xunit;

namespace HmiBuilder.Tests.Core;

/// <summary>
/// 真实拉包验证（需私有源 localhost:5000 在线）：用 NuGetPluginResolver
/// 从私有源真实拉取三个插件包，验证「源 → 落地 plugins 目录 → 提取 manifest」闭环。
/// 私有源不可达时自动跳过（Skip），避免破坏 CI / 离线环境。
/// </summary>
public class NuGetResolveIntegrationTests
{
    private const string PrivateSource = "http://localhost:5000/v3/index.json";

    private static bool IsPrivateSourceReachable()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            using HttpResponseMessage response = client.GetAsync(PrivateSource).GetAwaiter().GetResult();
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    [Fact]
    public async Task Resolve_ModbusTcp_FromPrivateSource()
    {
        if (!IsPrivateSourceReachable())
        {
            Assert.Skip("私有源 localhost:5000 不可达，跳过真实拉包集成测试。");
        }

        string target = Directory.CreateTempSubdirectory("plugins").FullName;
        try
        {
            var resolver = new NuGetPluginResolver(
                [new NuGetSourceConfig(PrivateSource)],
                target);

            ResolvedPlugin? resolved = await resolver.ResolveAsync("hmi.driver.modbus-tcp");

            Assert.NotNull(resolved);
            Assert.Equal("hmi.driver.modbus-tcp", resolved!.Manifest.Id);
            Assert.True(File.Exists(resolved.AssemblyPath), "包未落地到 plugins 目录");
            Assert.EndsWith(".nupkg", resolved.AssemblyPath, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(target, recursive: true);
        }
    }

    [Fact]
    public async Task Resolve_AlarmEngine_FromPrivateSource()
    {
        if (!IsPrivateSourceReachable())
        {
            Assert.Skip("私有源 localhost:5000 不可达，跳过真实拉包集成测试。");
        }

        string target = Directory.CreateTempSubdirectory("plugins").FullName;
        try
        {
            var resolver = new NuGetPluginResolver([new NuGetSourceConfig(PrivateSource)], target);
            ResolvedPlugin? resolved = await resolver.ResolveAsync("hmi.logic.alarm-engine");

            Assert.NotNull(resolved);
            Assert.Equal("hmi.logic.alarm-engine", resolved!.Manifest.Id);
        }
        finally
        {
            Directory.Delete(target, recursive: true);
        }
    }

    [Fact]
    public async Task Resolve_TrendChart_FromPrivateSource()
    {
        if (!IsPrivateSourceReachable())
        {
            Assert.Skip("私有源 localhost:5000 不可达，跳过真实拉包集成测试。");
        }

        string target = Directory.CreateTempSubdirectory("plugins").FullName;
        try
        {
            var resolver = new NuGetPluginResolver([new NuGetSourceConfig(PrivateSource)], target);
            ResolvedPlugin? resolved = await resolver.ResolveAsync("hmi.ui.trend-chart");

            Assert.NotNull(resolved);
            Assert.Equal("hmi.ui.trend-chart", resolved!.Manifest.Id);
        }
        finally
        {
            Directory.Delete(target, recursive: true);
        }
    }
}
