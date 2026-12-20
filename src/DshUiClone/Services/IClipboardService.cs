namespace DshUiClone.Services;

/// <summary>剪贴板抽象（消息复制按钮使用；失败静默）。</summary>
public interface IClipboardService
{
    /// <summary>写入纯文本；无窗口 / 无剪贴板时静默返回。</summary>
    Task SetTextAsync(string text);
}
