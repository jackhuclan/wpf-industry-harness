using System.Text.Json;

namespace HmiBuilder.Core.Hmi.Templates;

/// <summary>
/// 模板库 manifest 加载器：从模板库 manifest.json 反序列化出全部内置模板，
/// 构建 <see cref="HmiTemplateCatalog"/>。
///
/// manifest.json 结构：<c>{ "templates": [ { ...TemplateManifest... } ] }</c>。
/// 与 <see cref="HmiTemplateCatalog"/> 搭配：加载器负责「读文件」，目录负责「查询」。
/// 本类零 UI 依赖、零框架依赖，可被 Core 逻辑与 App 前端共用。
/// </summary>
public static class TemplateManifestLoader
{
    /// <summary>manifest.json 顶层结构。</summary>
    private sealed record ManifestFile(List<TemplateManifest>? templates);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    /// <summary>
    /// 从 manifest.json 文本加载模板清单。
    /// </summary>
    /// <param name="json">manifest.json 的完整文本。</param>
    /// <returns>反序列化出的模板列表（顺序即展示顺序）。</returns>
    /// <exception cref="InvalidOperationException">JSON 无法解析或模板列表为空时抛出。</exception>
    public static IReadOnlyList<IHmiTemplate> LoadFromJson(string json)
    {
        ManifestFile? file;
        try
        {
            file = JsonSerializer.Deserialize<ManifestFile>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("模板库 manifest 无法解析。", ex);
        }

        if (file?.templates is not { Count: > 0 })
        {
            throw new InvalidOperationException("模板库 manifest 为空或无法解析。");
        }

        return file.templates.Cast<IHmiTemplate>().ToList();
    }

    /// <summary>
    /// 从 manifest.json 文件路径加载模板清单并构建模板目录。
    /// </summary>
    /// <param name="manifestPath">manifest.json 绝对路径。</param>
    /// <returns>模板目录。</returns>
    public static HmiTemplateCatalog LoadCatalogFromFile(string manifestPath)
    {
        if (!File.Exists(manifestPath))
        {
            throw new FileNotFoundException($"模板库 manifest 不存在：{manifestPath}", manifestPath);
        }

        string json = File.ReadAllText(manifestPath);
        return new HmiTemplateCatalog(LoadFromJson(json));
    }
}
