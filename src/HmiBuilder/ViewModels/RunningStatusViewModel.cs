using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using HmiBuilder.Services;

namespace HmiBuilder.ViewModels;

/// <summary>
/// 运行态 VM：250ms tick 计算「深度求索中，用时 m:ss ···」；无起始时间时显示「深度求索中」。
/// </summary>
public partial class RunningStatusViewModel : ViewModelBase
{
    private DispatcherTimer? _timer;

    /// <summary>是否显示运行态。</summary>
    [ObservableProperty]
    private bool _isActive;

    /// <summary>运行态文案。</summary>
    [ObservableProperty]
    private string _text = Copy.Running;

    /// <summary>本轮开始时刻（停止后清空）。</summary>
    public DateTimeOffset? StartedAt { get; private set; }

    /// <summary>开始计时。</summary>
    public void Start()
    {
        StartedAt = DateTimeOffset.UtcNow;
        IsActive = true;
        Text = Copy.Running;
        if (_timer is null)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _timer.Tick += (_, _) => UpdateText();
        }

        _timer.Start();
    }

    /// <summary>停止计时。</summary>
    public void Stop()
    {
        _timer?.Stop();
        StartedAt = null;
        IsActive = false;
        Text = Copy.Running;
    }

    private void UpdateText()
    {
        if (StartedAt is not { } started)
        {
            Text = Copy.Running;
            return;
        }

        TimeSpan elapsed = DateTimeOffset.UtcNow - started;
        if (elapsed < TimeSpan.Zero)
        {
            elapsed = TimeSpan.Zero;
        }

        string clock = $"{(int)elapsed.TotalMinutes}:{elapsed.Seconds:00}";
        Text = string.Format(Copy.RunningWithTimeFormat, clock);
    }
}
