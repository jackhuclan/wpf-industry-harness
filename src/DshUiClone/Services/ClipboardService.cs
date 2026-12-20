using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace DshUiClone.Services;

/// <summary>通过顶层窗口取系统剪贴板写文本；任何失败只记 Trace（不弹窗、不打断 UI）。</summary>
public sealed class ClipboardService : IClipboardService
{
    private readonly Func<TopLevel?> _topLevelProvider;

    /// <summary>构造：注入 TopLevel 提供者（组合根传 MainWindow）。</summary>
    public ClipboardService(Func<TopLevel?> topLevelProvider)
    {
        _topLevelProvider = topLevelProvider;
    }

    /// <inheritdoc />
    public async Task SetTextAsync(string text)
    {
        try
        {
            TopLevel? topLevel = _topLevelProvider();
            IClipboard? clipboard = topLevel?.Clipboard;
            if (clipboard is null)
            {
                return;
            }

            await ClipboardExtensions.SetTextAsync(clipboard, text);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[clipboard] {ex.Message}");
        }
    }
}
