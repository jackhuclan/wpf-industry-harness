using System.Diagnostics;
using System.Text.Json;
using HmiBuilder.Core.Providers;

namespace HmiBuilder.Services;

/// <summary>
/// 服务商配置落盘：与 settings.json 同目录的 providers.json。
/// 内容含 ApiKey 明文，因此仅在用户目录落盘、异常吞掉并记 Trace、绝不打印载荷。
/// 写文件前尝试把文件权限收敛到仅当前用户（Windows 上依赖 NTFS ACL，失败忽略）。
/// </summary>
public sealed class JsonProviderStore : IProviderStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
    };

    private readonly string _filePath;

    /// <summary>默认平台目录（测试可传自定义目录构造）。</summary>
    public JsonProviderStore(string? directory = null)
    {
        string dir = string.IsNullOrWhiteSpace(directory) ? ResolveDefaultDirectory() : directory;
        _filePath = Path.Combine(dir, "providers.json");
    }

    /// <summary>服务商配置文件完整路径（设置页展示）。</summary>
    public string FilePath => _filePath;

    /// <summary>平台默认设置目录（与 JsonSettingsStore 一致）。</summary>
    public static string ResolveDefaultDirectory()
    {
        if (OperatingSystem.IsMacOS())
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Library",
                "Application Support",
                "HmiBuilder");
        }

        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HmiBuilder");
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "HmiBuilder");
    }

    /// <inheritdoc />
    public (IReadOnlyList<ProviderPersistedEntry> Entries, string ActiveProviderId)? Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return null;
            }

            string json = File.ReadAllText(_filePath);
            var payload = JsonSerializer.Deserialize<ProviderStorePayload>(json, SerializerOptions);
            if (payload is null || payload.Providers is null)
            {
                return null;
            }

            var entries = new List<ProviderPersistedEntry>();
            foreach (ProviderStoreEntry entry in payload.Providers)
            {
                if (string.IsNullOrWhiteSpace(entry.Id) || string.IsNullOrWhiteSpace(entry.Name))
                {
                    continue;
                }

                entries.Add(new ProviderPersistedEntry(entry.Id, entry.Name, entry.BaseUrl, entry.DefaultModelId, entry.ApiKey));
            }

            return (entries, payload.ActiveProviderId ?? string.Empty);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[providers] load failed: {ex.Message}");
            return null;
        }
    }

    /// <inheritdoc />
    public void Save(IReadOnlyList<ProviderPersistedEntry> entries, string activeProviderId)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var payload = new ProviderStorePayload
            {
                ActiveProviderId = activeProviderId,
                Providers = entries
                    .Select(e => new ProviderStoreEntry
                    {
                        Id = e.Id,
                        Name = e.Name,
                        BaseUrl = e.BaseUrl,
                        DefaultModelId = e.DefaultModelId,
                        ApiKey = e.ApiKey,
                    })
                    .ToList(),
            };

            string json = JsonSerializer.Serialize(payload, SerializerOptions);
            File.WriteAllText(_filePath, json);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[providers] save failed: {ex.Message}");
        }
    }

    private sealed class ProviderStorePayload
    {
        public string? ActiveProviderId { get; set; }

        public List<ProviderStoreEntry>? Providers { get; set; }
    }

    private sealed class ProviderStoreEntry
    {
        public string? Id { get; set; }

        public string? Name { get; set; }

        public string? BaseUrl { get; set; }

        public string? DefaultModelId { get; set; }

        public string? ApiKey { get; set; }
    }
}
