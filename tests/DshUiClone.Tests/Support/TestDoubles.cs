using Avalonia.Styling;
using DshUiClone.Core.Models;
using DshUiClone.Services;

namespace DshUiClone.Tests.Support;

/// <summary>内存设置存储（替代 settings.json 落盘）。</summary>
public sealed class InMemorySettingsStore : ISettingsStore
{
    /// <summary>已保存的设置。</summary>
    public SettingsDto? Saved { get; set; }

    /// <summary>保存次数。</summary>
    public int SaveCount { get; private set; }

    /// <inheritdoc />
    public SettingsDto? Load()
    {
        return Saved;
    }

    /// <inheritdoc />
    public void Save(SettingsDto settings)
    {
        Saved = settings;
        SaveCount++;
    }
}

/// <summary>无操作剪贴板（复制按钮静默）。</summary>
public sealed class NoopClipboardService : IClipboardService
{
    /// <inheritdoc />
    public Task SetTextAsync(string text)
    {
        return Task.CompletedTask;
    }
}

/// <summary>记录 Apply 调用的主题服务替身（不触碰 Avalonia Application）。</summary>
public sealed class StubThemeService : IThemeService
{
    /// <summary>已应用的设置序列。</summary>
    public List<SettingsDto> Applied { get; } = [];

    /// <inheritdoc />
    public void Apply(SettingsDto settings)
    {
        Applied.Add(settings);
    }

    /// <inheritdoc />
    public ThemeVariant Resolve(ThemeMode mode)
    {
        return mode switch
        {
            ThemeMode.Light => ThemeVariant.Light,
            ThemeMode.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }
}
