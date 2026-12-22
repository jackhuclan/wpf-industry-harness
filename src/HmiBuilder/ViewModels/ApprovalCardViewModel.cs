using Avalonia;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HmiBuilder.Core.Models;
using HmiBuilder.Services;

namespace HmiBuilder.ViewModels;

/// <summary>
/// 审批卡片 VM：1s 倒计时更新「拒绝 (Ns)」；倒计时到 0 只禁用按钮，不做本地判定（等 approval.resolved）。
/// </summary>
public partial class ApprovalCardViewModel : ChatNodeViewModel
{
    private readonly Func<ApprovalDecision, Task>? _resolve;
    private DispatcherTimer? _timer;
    private DateTimeOffset _expiresAt;

    /// <summary>审批标题。</summary>
    public string Headline { get; }

    /// <summary>审批说明。</summary>
    public string? Description { get; }

    /// <summary>命令预览。</summary>
    public string? Command { get; }

    /// <summary>风险级别。</summary>
    public ApprovalRisk Risk { get; }

    /// <summary>最终决定（null 表示未决）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDecide))]
    private ApprovalDecision? _decision;

    /// <summary>是否正在提交（按钮 pending）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDecide))]
    private bool _isPending;

    /// <summary>是否已处理（按钮禁用）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDecide))]
    private bool _isResolved;

    /// <summary>拒绝按钮文案（含倒计时秒数）。</summary>
    [ObservableProperty]
    private string _denyLabel = Copy.Deny;

    /// <summary>提示条文案。</summary>
    [ObservableProperty]
    private string _bannerText = Copy.ApprovalBannerWarn;

    /// <summary>结果说明（已允许 / 已拒绝 / 已超时）。</summary>
    [ObservableProperty]
    private string _statusNote = string.Empty;

    /// <summary>提示条是否警告色（未决）。</summary>
    [ObservableProperty]
    private bool _isWarnBanner = true;

    /// <summary>提示条是否错误色（拒绝）。</summary>
    [ObservableProperty]
    private bool _isErrorBanner;

    private bool _expired;

    /// <summary>按钮是否可点击（未决、未提交、未超时）。</summary>
    public bool CanDecide => !IsResolved && !IsPending && !_expired;

    /// <summary>构造；若来自快照且已有决定，直接进入已处理态。</summary>
    public ApprovalCardViewModel(string id, ApprovalDto approval, DateTimeOffset createdAt, Func<ApprovalDecision, Task>? resolve = null)
        : base(id, NodeKind.Approval, createdAt, new Thickness(0, 8, 0, 12))
    {
        _resolve = resolve;
        Headline = approval.Headline;
        Description = approval.Description;
        Command = approval.Command;
        Risk = approval.Risk;
        if (approval.Decision is { } existing)
        {
            ApplyResolved(existing);
        }
        else
        {
            StartCountdown();
        }
    }

    /// <summary>应用服务端决议（approval.resolved 事件或快照恢复）。</summary>
    public void ApplyResolved(ApprovalDecision decision)
    {
        _timer?.Stop();
        _timer = null;
        Decision = decision;
        IsResolved = true;
        IsPending = false;
        _expired = true;
        DenyLabel = Copy.Deny;
        IsWarnBanner = false;
        bool allowed = decision is ApprovalDecision.Allow or ApprovalDecision.AllowOnce;
        IsErrorBanner = !allowed;
        BannerText = allowed ? Copy.ApprovalBannerAllowed : Copy.ApprovalBannerDenied;
        StatusNote = decision switch
        {
            ApprovalDecision.Allow => Copy.StatusAllowed,
            ApprovalDecision.AllowOnce => Copy.StatusAllowOnce,
            _ => _timedOut ? Copy.StatusTimedOut : Copy.StatusDenied,
        };
        OnPropertyChanged(nameof(CanDecide));
    }

    private bool _timedOut;

    private void StartCountdown()
    {
        _expiresAt = DateTimeOffset.UtcNow.AddSeconds(120);
        UpdateCountdown();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => UpdateCountdown();
        _timer.Start();
    }

    private void UpdateCountdown()
    {
        TimeSpan remaining = _expiresAt - DateTimeOffset.UtcNow;
        int seconds = (int)Math.Ceiling(remaining.TotalSeconds);
        if (seconds <= 0)
        {
            _expired = true;
            _timedOut = true;
            _timer?.Stop();
            _timer = null;
            DenyLabel = string.Format(Copy.DenyCountdownFormat, 0);
            OnPropertyChanged(nameof(CanDecide));
            return;
        }

        DenyLabel = string.Format(Copy.DenyCountdownFormat, seconds);
    }

    /// <summary>允许。</summary>
    [RelayCommand]
    private async Task AllowAsync()
    {
        await SubmitAsync(ApprovalDecision.Allow);
    }

    /// <summary>拒绝。</summary>
    [RelayCommand]
    private async Task DenyAsync()
    {
        await SubmitAsync(ApprovalDecision.Deny);
    }

    private async Task SubmitAsync(ApprovalDecision decision)
    {
        if (!CanDecide || _resolve is null)
        {
            return;
        }

        IsPending = true;
        try
        {
            await _resolve(decision);
        }
        catch (Exception)
        {
            IsPending = false;
        }
    }
}
