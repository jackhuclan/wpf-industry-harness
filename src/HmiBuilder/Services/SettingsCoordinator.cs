using HmiBuilder.Core.Abstractions;
using HmiBuilder.Core.DeepSeek;
using HmiBuilder.Core.Errors;
using HmiBuilder.Core.Models;

namespace HmiBuilder.Services;

/// <summary>
/// 设置协调器：把「校验 → 后端更新 → 主题应用 → 本地落盘 → 事件通知」收在一处，
/// 供设置页、模型 chip 与启动回灌共用。
/// </summary>
public sealed class SettingsCoordinator
{
    private readonly IHarnessBackend _backend;
    private readonly IThemeService _theme;
    private readonly ISettingsStore _store;

    /// <summary>默认设置（浅色 / 14px / 默认服务商模型；见 DeepSeekOptions.DefaultModelId）。</summary>
    public static SettingsDto DefaultSettings { get; } = new(ThemeMode.Light, 14, DeepSeekOptions.DefaultModelId);

    /// <summary>当前生效设置。</summary>
    public SettingsDto Current { get; private set; } = DefaultSettings;

    /// <summary>设置变更（外观或模型）后触发。</summary>
    public event EventHandler? Changed;

    /// <summary>构造。</summary>
    public SettingsCoordinator(IHarnessBackend backend, IThemeService theme, ISettingsStore store)
    {
        _backend = backend;
        _theme = theme;
        _store = store;
    }

    /// <summary>
    /// 启动初始化：local 非空时回灌后端（写回 settings.json）；为空或校验失败则采用后端当前设置。
    /// </summary>
    public async Task InitializeAsync(SettingsDto? local)
    {
        if (local is null)
        {
            Current = await _backend.GetSettingsAsync();
            _theme.Apply(Current);
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }

        try
        {
            await UpdateAsync(new SettingsPatch(local.Theme, local.ContentFontSize, local.ModelId));
        }
        catch (HarnessException)
        {
            Current = await _backend.GetSettingsAsync();
            _theme.Apply(Current);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// 更新设置：后端校验失败抛 <see cref="HarnessException"/>（BadRequest）；
    /// 成功后应用主题、落盘并通知 Changed。写盘失败不影响返回值。
    /// </summary>
    public async Task UpdateAsync(SettingsPatch patch)
    {
        SettingsDto updated = await _backend.UpdateSettingsAsync(patch);
        Current = updated;
        _theme.Apply(updated);
        _store.Save(updated);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
