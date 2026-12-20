using Avalonia.Styling;
using DshUiClone.Core.Models;

namespace DshUiClone.Services;

/// <summary>主题与字号偏好应用抽象（便于测试替换）。</summary>
public interface IThemeService
{
    /// <summary>应用设置：切换 ThemeVariant 并写入 5 个字号资源。</summary>
    void Apply(SettingsDto settings);

    /// <summary>把主题模式映射为 Avalonia ThemeVariant（System → Default）。</summary>
    ThemeVariant Resolve(ThemeMode mode);
}
