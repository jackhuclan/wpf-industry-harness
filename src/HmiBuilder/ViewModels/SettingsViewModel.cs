using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HmiBuilder.Core.Abstractions;
using HmiBuilder.Core.Errors;
using HmiBuilder.Core.Models;
using HmiBuilder.Services;

namespace HmiBuilder.ViewModels;

/// <summary>
/// 设置页 VM：主题三选、正文字号滑杆（10–22，120ms 防抖落盘）、模型单选、服务商配置、NuGet 分区；错误行内提示、返回聊天。
/// </summary>
public partial class SettingsViewModel : ViewModelBase
{
    private readonly SettingsCoordinator _settings;
    private readonly IHarnessBackend _backend;
    private readonly ProviderCoordinator _providers;
    private readonly NuGetManagerViewModel? _nugetManager;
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

    /// <summary>服务商选项（带命令）。</summary>
    public ObservableCollection<ProviderOptionViewModel> ProviderOptions { get; } = [];

    /// <summary>服务商表单：Id（编辑态只读）。</summary>
    [ObservableProperty]
    private string _providerFormId = string.Empty;

    /// <summary>服务商表单：名称。</summary>
    [ObservableProperty]
    private string _providerFormName = string.Empty;

    /// <summary>服务商表单：接口地址。</summary>
    [ObservableProperty]
    private string _providerFormBaseUrl = string.Empty;

    /// <summary>服务商表单：默认模型。</summary>
    [ObservableProperty]
    private string _providerFormModel = string.Empty;

    /// <summary>服务商表单：API Key（密码框）。</summary>
    [ObservableProperty]
    private string _providerFormApiKey = string.Empty;

    /// <summary>是否处于「编辑已有服务商」模式（否则为新增模式）。</summary>
    [ObservableProperty]
    private bool _isEditingProvider;

    /// <summary>服务商表单是否可见。</summary>
    [ObservableProperty]
    private bool _isProviderFormVisible;

    /// <summary>服务商配置文件路径说明。</summary>
    [ObservableProperty]
    private string _providerFileInfo = string.Empty;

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

    /// <summary>请求打开模板选择弹窗（Shell 监听并弹出）。</summary>
    public event EventHandler? TemplatePickerRequested;

    /// <summary>NuGet 分区 VM（源管理 + 包搜索/下载）。</summary>
    public NuGetManagerViewModel? NuGetManager => _nugetManager;

    /// <summary>构造。</summary>
    public SettingsViewModel(
        SettingsCoordinator settings,
        IHarnessBackend backend,
        ProviderCoordinator providers,
        NuGetManagerViewModel? nugetManager = null)
    {
        _settings = settings;
        _backend = backend;
        _providers = providers;
        _nugetManager = nugetManager;
        _persistenceInfo = new JsonSettingsStore().FilePath;
        _providerFileInfo = new JsonProviderStore().FilePath;
        _settings.Changed += (_, _) => OnUi(SyncFromCoordinator);
        _providers.Changed += (_, _) => OnUi(SyncProvidersFromCoordinator);
        SyncFromCoordinator();
        SyncProvidersFromCoordinator();
    }

    /// <summary>进入设置页时刷新模型列表、当前值与 NuGet 源列表。</summary>
    public async Task RefreshAsync()
    {
        _nugetManager?.RefreshAsync();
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
            SyncProvidersFromCoordinator();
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

    /// <summary>打开界面模板选择弹窗。</summary>
    [RelayCommand]
    private void OpenTemplatePicker()
    {
        TemplatePickerRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>打开「新增服务商」表单。</summary>
    [RelayCommand]
    private void ShowAddProvider()
    {
        IsEditingProvider = false;
        ProviderFormId = string.Empty;
        ProviderFormName = string.Empty;
        ProviderFormBaseUrl = string.Empty;
        ProviderFormModel = string.Empty;
        ProviderFormApiKey = string.Empty;
        IsProviderFormVisible = true;
        ErrorMessage = null;
    }

    /// <summary>打开「编辑服务商」表单（预填，Id 只读，Key 留空表示保持不变）。</summary>
    [RelayCommand]
    private void EditProvider(ProviderOptionViewModel? option)
    {
        if (option is null)
        {
            return;
        }

        IsEditingProvider = true;
        ProviderFormId = option.Id;
        ProviderFormName = option.Name;
        ProviderFormBaseUrl = option.BaseUrl ?? string.Empty;
        ProviderFormModel = option.DefaultModelId ?? string.Empty;
        ProviderFormApiKey = string.Empty;
        IsProviderFormVisible = true;
        ErrorMessage = null;
    }

    /// <summary>保存服务商表单（新增或修改）。</summary>
    [RelayCommand]
    private async Task SaveProviderAsync()
    {
        string id = ProviderFormId.Trim();
        string name = ProviderFormName.Trim();
        try
        {
            var upsert = new ProviderUpsertDto(
                id,
                name,
                string.IsNullOrWhiteSpace(ProviderFormBaseUrl) ? null : ProviderFormBaseUrl.Trim(),
                string.IsNullOrWhiteSpace(ProviderFormModel) ? null : ProviderFormModel.Trim(),
                string.IsNullOrWhiteSpace(ProviderFormApiKey) ? null : ProviderFormApiKey.Trim());

            if (IsEditingProvider)
            {
                await _providers.UpdateAsync(upsert);
            }
            else
            {
                await _providers.AddAsync(upsert);
            }

            IsProviderFormVisible = false;
            ErrorMessage = null;
        }
        catch (HarnessException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    /// <summary>取消服务商表单编辑。</summary>
    [RelayCommand]
    private void CancelProvider()
    {
        IsProviderFormVisible = false;
        ErrorMessage = null;
    }

    private void OnProviderActivate(ProviderOptionViewModel option)
    {
        _ = ActivateProviderAsync(option.Id);
    }

    private void OnProviderEdit(ProviderOptionViewModel option)
    {
        EditProviderCommand.Execute(option);
    }

    private void OnProviderRemove(ProviderOptionViewModel option)
    {
        _ = RemoveProviderAsync(option.Id);
    }

    private async Task ActivateProviderAsync(string providerId)
    {
        try
        {
            await _providers.SetActiveAsync(providerId);
            ErrorMessage = null;
        }
        catch (HarnessException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    private async Task RemoveProviderAsync(string providerId)
    {
        try
        {
            await _providers.RemoveAsync(providerId);
            ErrorMessage = null;
        }
        catch (HarnessException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    private void SyncProvidersFromCoordinator()
    {
        ProviderConfigDto config = _providers.Current;
        ProviderOptions.Clear();
        foreach (ProviderDto provider in config.Providers)
        {
            ProviderOptions.Add(new ProviderOptionViewModel(
                provider.Id,
                provider.Name,
                provider.BaseUrl,
                provider.DefaultModelId,
                provider.IsCurrent,
                OnProviderActivate,
                OnProviderEdit,
                OnProviderRemove));
        }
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
