using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DshUiClone.Core.Models;
using DshUiClone.Services;

namespace DshUiClone.ViewModels;

/// <summary>
/// 输入卡 VM：受控文本、模型选择（chip + 弹出菜单）、四态发送键（禁用 / 发送 / 发送中 / 停止）。
/// </summary>
public partial class ComposerViewModel : ViewModelBase
{
    private readonly SettingsCoordinator _settings;
    private readonly Func<string, Task> _send;
    private readonly Func<Task> _stop;

    /// <summary>输入文本（TwoWay）。</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>当前模型 Id。</summary>
    [ObservableProperty]
    private string _selectedModelId = string.Empty;

    /// <summary>是否 Hero 态（占位与最小高不同）。</summary>
    [ObservableProperty]
    private bool _isHero = true;

    /// <summary>是否正在生成（按钮切为停止）。</summary>
    [ObservableProperty]
    private bool _isRunning;

    /// <summary>是否正在提交发送（按钮显示旋转弧）。</summary>
    [ObservableProperty]
    private bool _isSending;

    /// <summary>模型菜单是否打开。</summary>
    [ObservableProperty]
    private bool _isMenuOpen;

    /// <summary>可选模型。</summary>
    public ObservableCollection<ModelDto> Models { get; } = [];

    /// <summary>模型选项（带命令，供菜单模板直接绑定）。</summary>
    public ObservableCollection<ModelOptionViewModel> ModelOptions { get; } = [];

    /// <summary>当前模型显示名。</summary>
    public string SelectedModelLabel => Models.FirstOrDefault(m => m.Id == SelectedModelId)?.Label ?? SelectedModelId;

    /// <summary>上下文用量胶囊文本（设计基线；后续可接真实 usage）。</summary>
    public string ContextTokensText => "1214";

    /// <summary>输入区最小高度（Hero 52 / docked 36）。</summary>
    public double ComposerMinHeight => IsHero ? 52.0 : 36.0;

    /// <summary>占位文案（Hero / 会话内）。</summary>
    public string Placeholder => IsHero ? Copy.PlaceholderHero : Copy.PlaceholderDocked;

    /// <summary>占位是否可见（文本为空时）。</summary>
    public bool IsPlaceholderVisible => string.IsNullOrEmpty(Text);

    /// <summary>是否可发送。</summary>
    public bool CanSend => !IsRunning && !IsSending && !string.IsNullOrWhiteSpace(Text);

    /// <summary>主按钮是否可用（运行中可作为停止键）。</summary>
    public bool IsPrimaryEnabled => IsRunning || CanSend;

    /// <summary>主按钮提示文案。</summary>
    public string PrimaryActionTip => IsRunning ? Copy.TipStop : IsSending ? Copy.TipSending : Copy.TipSend;

    /// <summary>构造。</summary>
    public ComposerViewModel(SettingsCoordinator settings, Func<string, Task> send, Func<Task> stop)
    {
        _settings = settings;
        _send = send;
        _stop = stop;
    }

    /// <summary>填充模型列表（bootstrap 后调用）。</summary>
    public void SetModels(IReadOnlyList<ModelDto> models)
    {
        Models.Clear();
        ModelOptions.Clear();
        foreach (ModelDto model in models)
        {
            Models.Add(model);
            ModelOptions.Add(new ModelOptionViewModel(model.Id, model.Label, model.Provider, OnOptionSelected, string.Equals(model.Id, SelectedModelId, StringComparison.Ordinal)));
        }

        OnPropertyChanged(nameof(SelectedModelLabel));
    }

    /// <summary>清空输入（发送成功后）。</summary>
    public void ClearText()
    {
        Text = string.Empty;
    }

    partial void OnTextChanged(string value)
    {
        NotifyState();
        OnPropertyChanged(nameof(IsPlaceholderVisible));
    }

    partial void OnIsRunningChanged(bool value)
    {
        NotifyState();
    }

    partial void OnIsSendingChanged(bool value)
    {
        NotifyState();
    }

    partial void OnIsHeroChanged(bool value)
    {
        OnPropertyChanged(nameof(Placeholder));
        OnPropertyChanged(nameof(ComposerMinHeight));
    }

    partial void OnSelectedModelIdChanged(string value)
    {
        foreach (ModelOptionViewModel option in ModelOptions)
        {
            option.IsSelected = string.Equals(option.Id, value, StringComparison.Ordinal);
        }

        OnPropertyChanged(nameof(SelectedModelLabel));
    }

    private void NotifyState()
    {
        OnPropertyChanged(nameof(CanSend));
        OnPropertyChanged(nameof(IsPrimaryEnabled));
        OnPropertyChanged(nameof(PrimaryActionTip));
    }

    private void OnOptionSelected(ModelOptionViewModel option)
    {
        IsMenuOpen = false;
        if (string.Equals(option.Id, SelectedModelId, StringComparison.Ordinal))
        {
            return;
        }

        SelectedModelId = option.Id;
        _ = _settings.UpdateAsync(new SettingsPatch(ModelId: option.Id));
    }

    /// <summary>主按钮：运行中 → 停止；否则 → 发送。</summary>
    [RelayCommand]
    private async Task PrimaryActionAsync()
    {
        if (IsRunning)
        {
            await _stop();
            return;
        }

        if (!CanSend)
        {
            return;
        }

        string text = Text;
        await _send(text);
    }

    /// <summary>打开 / 关闭模型菜单。</summary>
    [RelayCommand]
    private void ToggleMenu()
    {
        IsMenuOpen = !IsMenuOpen;
    }

    /// <summary>选择模型（供外部命令式调用）。</summary>
    [RelayCommand]
    private void SelectModel(ModelDto? model)
    {
        if (model is null)
        {
            return;
        }

        IsMenuOpen = false;
        SelectedModelId = model.Id;
        _ = _settings.UpdateAsync(new SettingsPatch(ModelId: model.Id));
    }
}
