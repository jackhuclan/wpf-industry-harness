using System.Text.Json;

namespace HmiBuilder.Core.Hmi.Assembly;

/// <summary>
/// NuGet 源配置加载器：从本地配置文件（nuget.sources.json，不入库）或环境变量
/// 读取私有源地址与 API Key。凭据不硬编码、不写源码、不入库。
///
/// 读取顺序：
///  1. 本地配置文件 `nuget.sources.json`（仓库根，已 gitignore）
///  2. 环境变量（HMI_NUGET_SOURCES_JSON 指定配置文件路径，或直接 HMI_NUGET_API_KEY）
///  3. 兜底：仅默认公共源 nuget.org
/// </summary>
public static class NuGetSourceConfigLoader
{
    private const string DefaultConfigFileName = "nuget.sources.json";

    /// <summary>本地配置文件的结构（对应 nuget.sources.json）。</summary>
    private sealed record SourcesFile(List<SourceEntry>? sources);

    private sealed record SourceEntry(string source, string? apiKey);

    /// <summary>
    /// 加载 NuGet 源配置。
    /// </summary>
    /// <param name="configDirectory">配置文件所在目录（默认为当前目录，即仓库根）。</param>
    public static IReadOnlyList<NuGetSourceConfig> Load(string? configDirectory = null)
    {
        string dir = configDirectory ?? Directory.GetCurrentDirectory();
        string configPath = Path.Combine(dir, DefaultConfigFileName);

        if (File.Exists(configPath))
        {
            try
            {
                string json = File.ReadAllText(configPath);
                SourcesFile? file = JsonSerializer.Deserialize<SourcesFile>(json);
                if (file?.sources is { Count: > 0 })
                {
                    return file.sources
                        .Select(s => new NuGetSourceConfig(s.source, s.apiKey))
                        .ToList();
                }
            }
            catch (JsonException)
            {
                // 配置文件损坏则回退到环境变量/默认源。
            }
        }

        // 环境变量兜底：HMI_NUGET_API_KEY 配默认私有源地址。
        string? apiKey = Environment.GetEnvironmentVariable("HMI_NUGET_API_KEY");
        string? privateSource = Environment.GetEnvironmentVariable("HMI_NUGET_SOURCE");
        if (!string.IsNullOrEmpty(privateSource))
        {
            return [new NuGetSourceConfig(privateSource, apiKey)];
        }

        return [new NuGetSourceConfig(NuGet.Configuration.NuGetConstants.V3FeedUrl)];
    }
}
