using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DshUiClone.Core.Abstractions;
using DshUiClone.Core.Errors;
using DshUiClone.Core.Models;
using DshUiClone.Services;

namespace DshUiClone.ViewModels;

/// <summary>
/// 设置页 VM：主题三选、正文字号滑杆（10–22，120ms 防抖落盘）、模型单选；错误行内提示、返回聊天。
/// </summary>
public partial class SettingsViewModel : ViewModelBase
{
    private readonly SettingsCoordinator _settings;
    private readonly IHarnessBackend _backend;
    private CancellationTokenSource? _fontCts;

    /// <summary>当前主题模式。</summary>
    [ObservableProperty]
    private ThemeMode _theme = ThemeMode.Light;

    /// <summary>正文字号（滑杆 TwoWay，10–22）。</summary>
    [ObservableProperty]
    private double _fontSizeValue = 14;

    /// <summary>当前模型 Id。</summary>
    [ObservableProperty]
    private string _modelId = string.Empty;

    /// <summary>行内错误提示。</summary>
    [ObservableProperty]
    private string? _errorMessage;

    /// <summary>设置文件路径说明。</summary>
    [ObservableProperty]
    private string _persistenceInfo = string.Empty;

    /// <summary>浅色是否选中。</summary>
    [ObservableProperty]
    private bool _isLightSelected = true;

    /// <summary>深色是否选中。</summary>
    [ObservableProperty]
    private bool _isDarkSelected;

    /// <summary>跟随系统是否选中。</summary>
    [ObservableProperty]
    private bool _isSystemSelected;

    /// <summary>模型选项（带命令）。</summary>
    public ObservableCollection<ModelOptionViewModel> ModelOptions { get; } = [];

    /// <summary>版本号（通用分组展示）。</summary>
    public string Version => Copy.VersionValue;

    /// <summary>数据源说明。</summary>
    public string DataSource => Copy.DataSourceValue;

    /// <summary>字号数值文本。</summary>
    public string FontSizeDisplay => ((int)Math.Round(FontSizeValue)).ToString();

    /// <summary>是否有行内错误。</summary>
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>请求返回聊天视图（Shell 监听）。</summary>
    public event EventHandler? CloseRequested;

    /// <summary>构造。</summary>
    public SettingsViewModel(SettingsCoordinator settings, IHarnessBackend backend)
    {
        _settings = settings;
        _backend = backend;
        _persistenceInfo = new JsonSettingsStore().FilePath;
        _settings.Changed += (_, _) => OnUi(SyncFromCoordinator);
        SyncFromCoordinator();
    }

    /// <summary>进入设置页时刷新模型列表与当前值。</summary>
    public async Task RefreshAsync()
    {
        try
        {
            BootstrapDto bootstrap = await _backend.GetBootstrapAsync();
            await OnUiAsync(() =>
            {
                ModelOptions.Clear();
                foreach (ModelDto model in bootstrap.Models)
                {
                    ModelOptions.Add(new ModelOptionViewModel(model.Id, model.Label, model.Provider, OnModelOptionSelected, string.Equals(model.Id, bootstrap.Settings.ModelId, StringComparison.Ordinal)));
                }

                ApplySettings(bootstrap.Settings);
                ErrorMessage = null;
            });
        }
        catch (HarnessException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    partial void OnThemeChanged(ThemeMode value)
    {
        IsLightSelected = value == ThemeMode.Light;
        IsDarkSelected = value == ThemeMode.Dark;
        IsSystemSelected = value == ThemeMode.System;
    }

    partial void OnFontSizeValueChanged(double value)
    {
        OnPropertyChanged(nameof(FontSizeDisplay));
        ScheduleFontSizeApply((int)Math.Round(value));
    }

    partial void OnModelIdChanged(string value)
    {
        foreach (ModelOptionViewModel option in ModelOptions)
        {
            option.IsSelected = string.Equals(option.Id, value, StringComparison.Ordinal);
        }
    }

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
    }

    /// <summary>切换主题（三选命令）。</summary>
    [RelayCommand]
    private async Task SetThemeAsync(ThemeMode theme)
    {
        try
        {
            await _settings.UpdateAsync(new SettingsPatch(Theme: theme));
            ErrorMessage = null;
        }
        catch (HarnessException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    /// <summary>选择模型。</summary>
    [RelayCommand]
    private void SelectModel(ModelDto? model)
    {
        if (model is null)
        {
            return;
        }

        _ = ApplyModelAsync(model.Id);
    }

    /// <summary>返回聊天视图。</summary>
    [RelayCommand]
    private void Close()
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnModelOptionSelected(ModelOptionViewModel option)
    {
        ModelId = option.Id;
        _ = ApplyModelAsync(option.Id);
    }

    private async Task ApplyModelAsync(string modelId)
    {
        try
        {
            await _settings.UpdateAsync(new SettingsPatch(ModelId: modelId));
            ErrorMessage = null;
        }
        catch (HarnessException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    private void SyncFromCoordinator()
    {
        ApplySettings(_settings.Current);
    }

    private void ApplySettings(SettingsDto settings)
    {
        Theme = settings.Theme;
        if (Math.Abs(FontSizeValue - settings.ContentFontSize) > 0.01)
        {
            FontSizeValue = settings.ContentFontSize;
        }

        ModelId = settings.ModelId;
        foreach (ModelOptionViewModel option in ModelOptions)
        {
            option.IsSelected = string.Equals(option.Id, settings.ModelId, StringComparison.Ordinal);
        }
    }

    private void ScheduleFontSizeApply(int size)
    {
        _fontCts?.Cancel();
        _fontCts?.Dispose();
        var cts = new CancellationTokenSource();
        _fontCts = cts;
        _ = ApplyFontSizeAsync(size, cts.Token);
    }

    private async Task ApplyFontSizeAsync(int size, CancellationToken ct)
    {
        try
        {
            await Task.Delay(120, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (ct.IsCancellationRequested)
        {
            return;
        }

        try
        {
            await _settings.UpdateAsync(new SettingsPatch(ContentFontSize: Math.Clamp(size, 10, 22)));
            ErrorMessage = null;
        }
        catch (HarnessException ex)
        {
            ErrorMessage = ex.Message;
        }
    }
}
