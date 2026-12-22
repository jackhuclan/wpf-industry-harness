using System.Diagnostics;
using System.Text.Json;
using HmiBuilder.Core.Hmi.Assembly;

namespace HmiBuilder.Services;

/// <summary>
/// NuGet 源配置的 JSON 持久化（nuget.sources.user.json，位于 packages 目录旁的用户配置）。
/// 结构独立于仓库内已 gitignore 的 `nuget.sources.json`（供 agent 私有源），
/// 由用户在「源管理」界面维护；读写异常一律吞掉并记 Trace，不阻断 UI。
/// </summary>
public sealed class JsonNuGetSourceStore : INuGetSourceStore
{
    private const string FileName = "nuget.sources.user.json";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
    };

    private readonly string _filePath;

    /// <summary>构造；directory 为空则用「项目根目录 packages 目录」。</summary>
    public JsonNuGetSourceStore(string? directory = null)
    {
        string dir = string.IsNullOrWhiteSpace(directory) ? ResolveDefaultDirectory() : directory;
        _filePath = Path.Combine(dir, FileName);
    }

    /// <summary>配置文件完整路径（界面展示）。</summary>
    public string FilePath => _filePath;

    /// <summary>默认目录：项目根目录下的 packages 文件夹。</summary>
    public static string ResolveDefaultDirectory()
    {
        // 项目根：优先向上查找 .slnx / .sln 所在目录，退化为当前目录。
        string? root = FindRepoRoot(Directory.GetCurrentDirectory());
        string baseDir = root ?? Directory.GetCurrentDirectory();
        return Path.Combine(baseDir, "packages");
    }

    /// <inheritdoc />
    public IReadOnlyList<NuGetSource> Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return DefaultSources();
            }

            string json = File.ReadAllText(_filePath);
            List<NuGetSource>? sources = JsonSerializer.Deserialize<List<NuGetSource>>(json, SerializerOptions);
            if (sources is null)
            {
                return DefaultSources();
            }

            return sources.Where(IsValid).ToList();
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[nuget-sources] load failed: {ex.Message}");
            return DefaultSources();
        }
    }

    /// <inheritdoc />
    public void Save(IReadOnlyList<NuGetSource> sources)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(sources.ToList(), SerializerOptions);
            File.WriteAllText(_filePath, json);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[nuget-sources] save failed: {ex.Message}");
        }
    }

    private static bool IsValid(NuGetSource source)
    {
        return !string.IsNullOrWhiteSpace(source.Id) &&
               !string.IsNullOrWhiteSpace(source.Name) &&
               !string.IsNullOrWhiteSpace(source.SourceUrl);
    }

    private static List<NuGetSource> DefaultSources()
    {
        return [new NuGetSource("src-1", "NuGet.org", "https://api.nuget.org/v3/index.json")];
    }

    private static string? FindRepoRoot(string start)
    {
        DirectoryInfo? dir = new(start);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "HmiBuilder.slnx")) ||
                File.Exists(Path.Combine(dir.FullName, "HmiBuilder.sln")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        return null;
    }
}
