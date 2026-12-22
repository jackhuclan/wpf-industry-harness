using Avalonia.Styling;
using HmiBuilder.Core.Hmi.Assembly;
using HmiBuilder.Core.Models;
using HmiBuilder.Core.Providers;
using HmiBuilder.Services;

namespace HmiBuilder.Tests.Support;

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

/// <summary>内存 NuGet 源存储（替代 nuget.sources.user.json 落盘）。</summary>
public sealed class InMemoryNuGetSourceStore : INuGetSourceStore
{
    private IReadOnlyList<NuGetSource> _sources = [];

    /// <summary>构造；可选传入初始源。</summary>
    public InMemoryNuGetSourceStore(IReadOnlyList<NuGetSource>? initial = null)
    {
        _sources = initial ?? [];
    }

    /// <summary>保存次数。</summary>
    public int SaveCount { get; private set; }

    /// <inheritdoc />
    public IReadOnlyList<NuGetSource> Load() => _sources;

    /// <inheritdoc />
    public void Save(IReadOnlyList<NuGetSource> sources)
    {
        _sources = sources.ToList();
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

/// <summary>内存服务商存储（替代 providers.json 落盘）。</summary>
public sealed class InMemoryProviderStore : IProviderStore
{
    /// <summary>已保存的条目（测试可预置）。</summary>
    public IReadOnlyList<ProviderPersistedEntry>? Entries { get; set; }

    /// <summary>已保存的生效 provider Id（测试可预置）。</summary>
    public string? ActiveProviderId { get; set; }

    /// <summary>保存次数。</summary>
    public int SaveCount { get; private set; }

    /// <inheritdoc />
    public (IReadOnlyList<ProviderPersistedEntry> Entries, string ActiveProviderId)? Load()
    {
        return Entries is null ? null : (Entries, ActiveProviderId ?? string.Empty);
    }

    /// <inheritdoc />
    public void Save(IReadOnlyList<ProviderPersistedEntry> entries, string activeProviderId)
    {
        Entries = entries;
        ActiveProviderId = activeProviderId;
        SaveCount++;
    }
}
