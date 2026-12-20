namespace DshUiClone.Services;

/// <summary>全部中文文案（View / VM 不硬编码中文；PRD §4.6 为基线）。</summary>
public static class Copy
{
    public const string AppName = "DeepSeek Harness";
    public const string WindowTitleFormat = "{0} — {1}";

    // 侧栏
    public const string NewSession = "新建会话";
    public const string ShortcutHintNewSession = "⌘N";
    public const string Workspace = "工作区";
    public const string Sessions = "会话";
    public const string NoSessions = "暂无会话";
    public const string Yesterday = "昨天";
    public const string Settings = "设置";
    public const string Delete = "删除";
    public const string CollapseSidebar = "收起侧边栏";
    public const string OpenSidebar = "打开侧边栏";

    // Hero / 输入卡
    public const string HeroTitle = "探索未至之境";
    public const string PreviewBadge = "预览版";
    public const string SelectWorkspace = "选择工作区";
    public const string PlaceholderHero = "描述你想要构建的内容,\n调用指令, @ 文件或对话";
    public const string PlaceholderDocked = "发消息或创建任务,\n调用指令, @ 文件或对话";
    public const string PlaceholderNoWorkspace = "选择一个工作区开始";
    public const string ModeLabel = "智能体";

    // 运行态
    public const string Running = "深度求索中";
    public const string RunningWithTimeFormat = "深度求索中，用时 {0} ···";
    public const string TipSend = "发送消息";
    public const string TipStop = "停止生成";
    public const string TipContinue = "继续生成";
    public const string TipSending = "正在发送消息";

    // 节点
    public const string Thinking = "思考";
    public const string Interrupted = "已中断";
    public const string Processing = "处理中";
    public const string RequestFailed = "请求出错";
    public const string CopyText = "复制";
    public const string Retry = "重试";
    public const string DefaultTitle = "新会话";
    public const string Unnamed = "未命名";

    // 审批
    public const string Allow = "允许";
    public const string AllowOnce = "允许一次";
    public const string Deny = "拒绝";
    public const string DenyCountdownFormat = "拒绝 ({0}s)";
    public const string ApprovalBannerWarn = "需要你的确认";
    public const string ApprovalBannerAllowed = "已允许执行";
    public const string ApprovalBannerDenied = "已拒绝执行";
    public const string StatusAllowed = "已允许";
    public const string StatusAllowOnce = "已允许一次";
    public const string StatusDenied = "已拒绝";
    public const string StatusTimedOut = "已超时";

    // 设置页
    public const string Back = "返回";
    public const string Appearance = "外观";
    public const string General = "通用";
    public const string Theme = "主题";
    public const string ThemeLight = "浅色";
    public const string ThemeDark = "深色";
    public const string ThemeSystem = "跟随系统";
    public const string ContentFontSize = "正文字号";
    public const string Model = "模型";
    public const string DataSource = "数据源";
    public const string DataSourceValue = "进程内内存";
    public const string Version = "版本";
    public const string VersionValue = "0.1.0";
    public const string SettingsFile = "设置文件";

    // 错误
    public const string EmptyMessage = "消息内容不能为空";
    public const string SendFailed = "发送失败";
    public const string LoadFailed = "加载失败";
}
