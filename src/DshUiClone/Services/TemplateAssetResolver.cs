using DshUiClone.Core.Hmi.Templates;

namespace DshUiClone.Services;

/// <summary>
/// 模板资产解析器：把模板 manifest 里的「相对截图路径」解析为可被 UI 加载的「绝对文件路径」。
///
/// 设计：模板截图是仓库内静态资产（`templates/hmi-templates/assets/...`），
/// 运行时从本地文件系统加载（零网络，符合架构守卫），而非嵌入主程序二进制。
/// </summary>
public interface ITemplateAssetResolver
{
    /// <summary>
    /// 解析模板截图的绝对文件路径。
    /// </summary>
    /// <param name="template">模板。</param>
    /// <returns>截图绝对路径；文件不存在时返回 null（调用方应降级显示占位）。</returns>
    string? ResolveScreenshotPath(IHmiTemplate template);

    /// <summary>
    /// 解析「相对 assets 根的截图路径」为绝对文件路径。
    /// </summary>
    /// <param name="relativePath">相对路径（如 screenshots/scada/001_xxx.jpg）。</param>
    string? ResolveRelativePath(string? relativePath);
}

/// <summary>
/// 默认实现：以「仓库根/templates/hmi-templates/」为基准解析相对路径。
/// 仓库根通过向上查找 DshUiClone.slnx 定位。
/// </summary>
public sealed class TemplateAssetResolver : ITemplateAssetResolver
{
    private readonly string _assetsRoot;

    /// <summary>构造；可显式传入 assets 根目录（测试用）。</summary>
    public TemplateAssetResolver(string? assetsRoot = null)
    {
        _assetsRoot = assetsRoot ?? ResolveDefaultAssetsRoot();
    }

    /// <summary>默认 assets 根：仓库根/templates/hmi-templates/。</summary>
    public static string ResolveDefaultAssetsRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "DshUiClone.slnx")) ||
                File.Exists(Path.Combine(dir.FullName, "DshUiClone.sln")))
            {
                return Path.Combine(dir.FullName, "templates", "hmi-templates");
            }

            dir = dir.Parent;
        }

        // 兜底：无法定位仓库根时退回到当前目录。
        return Path.Combine(Directory.GetCurrentDirectory(), "templates", "hmi-templates");
    }

    /// <inheritdoc />
    public string? ResolveScreenshotPath(IHmiTemplate template) =>
        ResolveRelativePath(template.ScreenshotPath);

    /// <inheritdoc />
    public string? ResolveRelativePath(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return null;
        }

        string path = Path.Combine(_assetsRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(path) ? path : null;
    }
}
