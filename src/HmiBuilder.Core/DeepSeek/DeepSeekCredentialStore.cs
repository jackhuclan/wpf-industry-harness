using System.Text.Json;

namespace HmiBuilder.Core.DeepSeek;

/// <summary>
/// DeepSeek API Key 安全读取：优先环境变量 <c>DEEPSEEK_API_KEY</c>，其次平台用户目录下的 <c>secrets.json</c>。
/// 不读取仓库内文件、不写日志、返回前去除空白。
/// </summary>
public static class DeepSeekCredentialStore
{
    private const string SecretFileName = "secrets.json";
    private const string SecretProperty = "deepseekApiKey";

    /// <summary>
    /// 解析密钥文件路径（与设置目录一致：macOS ~/Library/Application Support/HmiBuilder，
    /// Windows %APPDATA%\HmiBuilder，Linux $XDG_CONFIG_HOME/HmiBuilder 或 ~/.config/HmiBuilder）。
    /// </summary>
    public static string ResolveSecretsFilePath()
    {
        return Path.Combine(ResolveDirectory(), SecretFileName);
    }

    /// <summary>解析平台用户配置目录。</summary>
    public static string ResolveDirectory()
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

        string xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") ?? string.Empty;
        string baseDir = string.IsNullOrWhiteSpace(xdg)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config")
            : xdg;
        return Path.Combine(baseDir, "HmiBuilder");
    }

    /// <summary>读取 API Key：环境变量优先，其次 secrets.json；都没有则返回 null。</summary>
    public static string? LoadApiKey()
    {
        string? env = Environment.GetEnvironmentVariable(DeepSeekOptions.EnvVarName);
        if (!string.IsNullOrWhiteSpace(env))
        {
            return env.Trim();
        }

        string path = ResolveSecretsFilePath();
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty(SecretProperty, out JsonElement element)
                && element.ValueKind == JsonValueKind.String)
            {
                string? value = element.GetString();
                return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            }
        }
        catch (Exception)
        {
            // 配置文件损坏/无权限：视为未配置，不泄漏其内容。
        }

        return null;
    }
}
