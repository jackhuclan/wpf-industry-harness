using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using DshUiClone.Core.Models;
using DshUiClone.Services;
using Xunit;

namespace DshUiClone.Tests.Headless;

/// <summary>
/// 主题 Token 审计（QA 独立编写）：逐项对照 PRD §4.2 的浅 / 深色值（8 位 hex 中前两位为 alpha 的 8bit 取整），
/// 并验证 ThemeService 按 ARCHITECTURE §3.6 的字号联动公式写入 5 个运行时资源。
/// </summary>
public class ThemeTokenAuditTests
{
    [AvaloniaTheory]
    [InlineData("dsw-alias-bg-base", "#FFFFFF", "#151517")]
    [InlineData("dsw-specific-sidebar-fill", "#F9FAFB", "#1B1B1C")]
    [InlineData("dsw-alias-bg-layer-1", "#FFFFFF", "#232324")]
    [InlineData("dsw-alias-bg-layer-2", "#FFFFFF", "#2C2C2E")]
    [InlineData("dsw-alias-bg-layer-3", "#FFFFFF", "#353638")]
    [InlineData("dsw-alias-bg-mask-1", "#3D000000", "#80000000")]
    [InlineData("dsw-specific-bubble", "#EDF3FE", "#2C2C2E")]
    [InlineData("dsw-specific-input-major", "#FFFFFF", "#2C2C2E")]
    [InlineData("dsw-specific-selector", "#F5F6F7", "#353638")]
    [InlineData("dsw-alias-button-info-fill", "#4176E6", "#7AAAFF")]
    [InlineData("dsw-alias-button-info-hover", "#7AAAFF", "#4176E6")]
    [InlineData("dsw-alias-button-primary-fill", "#0F1115", "#F9FAFB")]
    [InlineData("dsw-alias-button-elevated-fill", "#FFFFFF", "#43454A")]
    [InlineData("dsw-alias-state-warn-primary", "#F59E0B", "#F59E0B")]
    [InlineData("dsw-alias-state-warn-secondary", "#F7AD31", "#F7AD31")]
    [InlineData("dsw-alias-state-warn-tertiary", "#FEF5E7", "#27241F")]
    [InlineData("dsw-alias-state-error-primary", "#EC1313", "#F25A5A")]
    [InlineData("dsw-alias-state-success-primary", "#22C55E", "#22C55E")]
    [InlineData("dsw-alias-state-done-primary", "#7C3AED", "#A78BFA")]
    [InlineData("dsw-alias-state-business-primary", "#4176E6", "#7AAAFF")]
    [InlineData("dsw-alias-label-primary", "#0F1115", "#F9FAFB")]
    [InlineData("dsw-alias-label-secondary", "#61666B", "#CFD3D6")]
    [InlineData("dsw-alias-label-tertiary", "#81858C", "#ADB2B8")]
    [InlineData("dsw-alias-label-caption", "#ADB2B8", "#81858C")]
    [InlineData("dsw-alias-label-on-color", "#FFFFFF", "#FFFFFF")]
    [InlineData("dsw-alias-link", "#4176E6", "#7AAAFF")]
    [InlineData("dsw-alias-border-l1", "#0A000000", "#0FFFFFFF")]
    [InlineData("dsw-alias-border-l2", "#1A000000", "#1FFFFFFF")]
    [InlineData("dsw-alias-border-l3", "#1F000000", "#29FFFFFF")]
    [InlineData("dsw-alias-border-l4", "#29000000", "#33FFFFFF")]
    [InlineData("dsw-alias-interactive-bg-hover", "#0F263148", "#14FFFFFF")]
    [InlineData("dsw-alias-interactive-bg-active", "#1A263148", "#24FFFFFF")]
    [InlineData("dsw-alias-interactive-bg-hover-solid", "#F1F3F5", "#353638")]
    [InlineData("dsw-alias-markdown-code-block", "#F9FAFB", "#1B1B1C")]
    [InlineData("dsw-alias-markdown-code-block-banner", "#F9FAFB", "#2C2C2E")]
    [InlineData("dsw-alias-markdown-inline-code", "#FAFAFA", "#292929")]
    [InlineData("dsw-alias-toast-bg", "#353638", "#43454A")]
    [InlineData("dsw-alias-scrollbar-bg-l1", "#E5E5E5", "#3C3C3D")]
    [InlineData("dsw-alias-label-deep-diving", "#345EBA", "#7D9ADE")]
    [InlineData("dsw-alias-label-deep-diving-shimmer", "#243D80", "#8ABCFE")]
    [InlineData("dsw-alias-label-primary-bluish", "#0E3074", "#F9FAFB")]
    public void Token_MatchesPrdTable_InLightAndDark(string key, string lightHex, string darkHex)
    {
        Application app = Application.Current!;

        Assert.True(app.TryFindResource(key, ThemeVariant.Light, out object? lightValue), $"Light 缺少 token：{key}");
        Assert.Equal(Color.Parse(lightHex), Assert.IsType<SolidColorBrush>(lightValue).Color);

        Assert.True(app.TryFindResource(key, ThemeVariant.Dark, out object? darkValue), $"Dark 缺少 token：{key}");
        Assert.Equal(Color.Parse(darkHex), Assert.IsType<SolidColorBrush>(darkValue).Color);
    }

    [AvaloniaFact]
    public void ElevationResources_ExistInBothThemes()
    {
        Application app = Application.Current!;
        foreach (string key in new[] { "dsw-elevation-soft", "dsw-elevation-prominent" })
        {
            Assert.True(app.TryFindResource(key, ThemeVariant.Light, out object? light), $"Light 缺少 {key}");
            Assert.IsType<BoxShadows>(light);
            Assert.True(app.TryFindResource(key, ThemeVariant.Dark, out object? dark), $"Dark 缺少 {key}");
            Assert.IsType<BoxShadows>(dark);
        }
    }

    [AvaloniaFact]
    public void ThemeService_Apply_SwitchesVariantAndWritesFontScaleFormula()
    {
        Application app = Application.Current!;
        var service = new ThemeService();
        try
        {
            // 默认 14px：delta=0 → 14/24/13/18/11
            service.Apply(new SettingsDto(ThemeMode.Light, 14, "deepseek-v3"));
            Assert.Equal(ThemeVariant.Light, app.RequestedThemeVariant);
            Assert.Equal(14.0, Assert.IsType<double>(app.Resources["dsh-content-font-size"]));
            Assert.Equal(24.0, Assert.IsType<double>(app.Resources["dsh-body-line-height"]));
            Assert.Equal(13.0, Assert.IsType<double>(app.Resources["dsh-secondary-font-size"]));
            Assert.Equal(18.0, Assert.IsType<double>(app.Resources["dsh-secondary-line-height"]));
            Assert.Equal(11.0, Assert.IsType<double>(app.Resources["dsh-code-font-size"]));

            // 上限 22px：delta=8 → 22/32 / secondary=min(21,max(13,20))=20 / 26 / 11
            service.Apply(new SettingsDto(ThemeMode.Dark, 22, "deepseek-v3"));
            Assert.Equal(ThemeVariant.Dark, app.RequestedThemeVariant);
            Assert.Equal(22.0, Assert.IsType<double>(app.Resources["dsh-content-font-size"]));
            Assert.Equal(32.0, Assert.IsType<double>(app.Resources["dsh-body-line-height"]));
            Assert.Equal(20.0, Assert.IsType<double>(app.Resources["dsh-secondary-font-size"]));
            Assert.Equal(26.0, Assert.IsType<double>(app.Resources["dsh-secondary-line-height"]));

            // 下限 10px：delta=-4 → 10/20 / secondary=min(9,max(13,8))=9 / 14 / 11
            service.Apply(new SettingsDto(ThemeMode.System, 10, "deepseek-v3"));
            Assert.Equal(ThemeVariant.Default, app.RequestedThemeVariant);
            Assert.Equal(10.0, Assert.IsType<double>(app.Resources["dsh-content-font-size"]));
            Assert.Equal(20.0, Assert.IsType<double>(app.Resources["dsh-body-line-height"]));
            Assert.Equal(9.0, Assert.IsType<double>(app.Resources["dsh-secondary-font-size"]));
            Assert.Equal(14.0, Assert.IsType<double>(app.Resources["dsh-secondary-line-height"]));

            // 越界值被钳制到 22（后端已校验，这里验证 UI 侧兜底）。
            service.Apply(new SettingsDto(ThemeMode.Light, 99, "deepseek-v3"));
            Assert.Equal(22.0, Assert.IsType<double>(app.Resources["dsh-content-font-size"]));
        }
        finally
        {
            service.Apply(new SettingsDto(ThemeMode.Light, 14, "deepseek-v3"));
            app.RequestedThemeVariant = ThemeVariant.Default;
        }
    }
}
