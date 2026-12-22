using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using HmiBuilder.Core.Models;

namespace HmiBuilder.Services;

/// <summary>
/// 设置落盘：macOS ~/Library/Application Support/HmiBuilder/settings.json、
/// Windows %APPDATA%\HmiBuilder\、Linux ~/.config/HmiBuilder/。读写异常一律吞掉并记 Trace。
/// </summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _filePath;

    /// <summary>默认平台目录（测试可传自定义目录构造）。</summary>
    public JsonSettingsStore(string? directory = null)
    {
        string dir = string.IsNullOrWhiteSpace(directory) ? ResolveDefaultDirectory() : directory;
        _filePath = Path.Combine(dir, "settings.json");
    }

    /// <summary>设置文件完整路径（设置页展示）。</summary>
    public string FilePath => _filePath;

    /// <summary>平台默认设置目录。</summary>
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
    public SettingsDto? Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return null;
            }

            string json = File.ReadAllText(_filePath);
            SettingsDto? settings = JsonSerializer.Deserialize<SettingsDto>(json, SerializerOptions);
            if (settings is null)
            {
                return null;
            }

            if (!Enum.IsDefined(settings.Theme) || settings.ContentFontSize is < 10 or > 22 || string.IsNullOrWhiteSpace(settings.ModelId))
            {
                return null;
            }

            return settings;
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[settings] load failed: {ex.Message}");
            return null;
        }
    }

    /// <inheritdoc />
    public void Save(SettingsDto settings)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(settings, SerializerOptions);
            File.WriteAllText(_filePath, json);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[settings] save failed: {ex.Message}");
        }
    }
}
