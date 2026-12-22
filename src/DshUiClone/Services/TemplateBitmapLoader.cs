using Avalonia.Media.Imaging;

namespace DshUiClone.Services;

/// <summary>
/// 模板截图位图加载器：把截图相对路径解析为绝对路径后加载为 <see cref="Bitmap"/>。
/// 加载失败（文件缺失 / 损坏）返回 null，由调用方降级显示占位。
/// </summary>
public static class TemplateBitmapLoader
{
    /// <summary>
    /// 创建「相对截图路径 → 位图」的委托（供模板 VM 构造注入）。
    /// </summary>
    /// <param name="resolver">资产解析器。</param>
    public static Func<string?, Bitmap?> Create(ITemplateAssetResolver resolver)
    {
        return relativePath =>
        {
            string? absolute = resolver.ResolveRelativePath(relativePath);
            if (absolute is null)
            {
                return null;
            }

            try
            {
                return new Bitmap(absolute);
            }
            catch
            {
                return null;
            }
        };
    }
}
