namespace HmiBuilder.Core.Errors;

/// <summary>方法调用失败的错误码（替代网络状态码）。</summary>
public enum HarnessErrorCode
{
    BadRequest,
    NotFound,
    TurnRunning,
    ApprovalClosed,
    Internal,
}

/// <summary>方法调用失败统一异常；UI 按 <see cref="Code"/> 决定提示与回退。</summary>
public sealed class HarnessException : Exception
{
    /// <summary>错误码。</summary>
    public HarnessErrorCode Code { get; }

    /// <summary>构造异常。</summary>
    public HarnessException(HarnessErrorCode code, string message, Exception? inner = null)
        : base(message, inner)
    {
        Code = code;
    }
}
