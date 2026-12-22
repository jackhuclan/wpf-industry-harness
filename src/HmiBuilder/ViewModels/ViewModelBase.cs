using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace HmiBuilder.ViewModels;

/// <summary>
/// 全部 ViewModel 的基类：提供 UI 线程回封助手（后台完成任务后安全改写绑定集合）。
/// </summary>
public abstract class ViewModelBase : ObservableObject
{
    /// <summary>当前是否在 UI 线程。</summary>
    protected static bool IsUiThread => Dispatcher.UIThread.CheckAccess();

    /// <summary>在 UI 线程执行（已在则直接执行，否则 Post）。</summary>
    protected static void OnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
            return;
        }

        Dispatcher.UIThread.Post(action);
    }

    /// <summary>在 UI 线程执行并等待完成。</summary>
    protected static Task OnUiAsync(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            try
            {
                action();
                return Task.CompletedTask;
            }
            catch (Exception ex)
            {
                return Task.FromException(ex);
            }
        }

        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                action();
                tcs.TrySetResult();
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });
        return tcs.Task;
    }

    /// <summary>在 UI 线程执行异步动作并等待完成。</summary>
    protected static async Task OnUiAsync(Func<Task> action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            await action();
            return;
        }

        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                await action();
                tcs.TrySetResult();
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });
        await tcs.Task;
    }
}
