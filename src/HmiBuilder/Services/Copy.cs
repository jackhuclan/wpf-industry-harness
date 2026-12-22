namespace HmiBuilder.Services;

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
    public const string PlaceholderHero = "描述你想要构建的内容，/ 调用指令，@ 文件或对话";
    public const string PlaceholderDocked = "发消息或创建任务，/ 调用指令，@ 文件或对话";
    public const string PlaceholderNoWorkspace = "选择一个工作区开始";
    public const string ModeLabel = "智能体";
    public const string PermissionLabel = "工作区内修改";
    public const string AgentPresetLabel = "标准模式";
    public const string ModelEffort = "High";
    public const string InputCommandsTip = "添加文件或调用指令";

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
    public const string Providers = "服务商";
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
    public const string ProviderAdd = "新增服务商";
    public const string ProviderName = "名称";
    public const string ProviderBaseUrl = "接口地址";
    public const string ProviderModel = "默认模型";
    public const string ProviderApiKey = "API Key";
    public const string ProviderCurrent = "当前";
    public const string ProviderSetActive = "设为当前";
    public const string ProviderEdit = "编辑";
    public const string ProviderSave = "保存";
    public const string ProviderCancel = "取消";
    public const string ProviderFile = "服务商配置";
    public const string ProviderApiKeyHint = "留空表示保持原 Key 不变";

    // 消息元信息 / 用量
    public const string CompletedStatusFormat = "已完成，用时 {0} 秒";
    public const string CompletedStatus = "已完成";
    public const string StoppedStatusFormat = "已停止，用时 {0} 秒";
    public const string StoppedStatus = "已停止";
    public const string ErrorStatus = "执行失败";
    public const string UsageFormat = "用量 {0} tok";
    public const string UsageTipFormat = "输入 {0} · 输出 {1} tok";
    public const string Copied = "已复制";
    public const string Like = "点赞";
    public const string Dislike = "点踩";
    public const string Share = "分享";
    public const string ShareUnavailable = "分享功能暂未开放";
    public const string AttachUnavailable = "添加文件/指令暂未开放";

    // 错误
    public const string EmptyMessage = "消息内容不能为空";
    public const string SendFailed = "发送失败";
    public const string LoadFailed = "加载失败";

    // NuGet 包管理
    public const string NuGetPackages = "NuGet 包";
    public const string NuGetSources = "源";
    public const string NuGetSourceAdd = "新增源";
    public const string NuGetSourceEdit = "编辑";
    public const string NuGetSourceDelete = "删除";
    public const string NuGetSourceEnable = "启用";
    public const string NuGetSourceDisable = "禁用";
    public const string NuGetSourceName = "名称";
    public const string NuGetSourceUrl = "地址";
    public const string NuGetSourceApiKey = "API Key";
    public const string NuGetSourceEnabled = "启用";
    public const string NuGetSourceEmpty = "暂无源";
    public const string NuGetSearch = "搜索包";
    public const string NuGetSearchPlaceholder = "按包 ID 或关键字搜索";
    public const string NuGetSearchHint = "未搜索";
    public const string NuGetSearching = "搜索中…";
    public const string NuGetNoResult = "未找到匹配的包";
    public const string NuGetVersion = "版本";
    public const string NuGetPackageId = "包 ID";
    public const string NuGetDownload = "下载";
    public const string NuGetDownloading = "下载中…";
    public const string NuGetDownloaded = "已下载";
    public const string NuGetTargetDirectory = "下载目录";
    public const string NuGetAuthors = "作者";
    public const string NuGetDescription = "描述";
    public const string NuGetIncludePrerelease = "包含预发布版本";
    public const string NuGetDownloadedTipFormat = "已下载 {0}";
    public const string NuGetStatus = "状态";
    public const string NuGetIdle = "就绪";

    // 界面模板
    public const string HmiTemplate = "界面模板";
    public const string HmiTemplatePick = "选择界面模板";
    public const string HmiTemplateCategoryScada = "监控大屏";
    public const string HmiTemplateCategoryHmi = "设备面板";
    public const string HmiTemplateCategoryUi = "数据看板";
    public const string HmiTemplateApply = "应用";
    public const string HmiTemplateSkip = "使用默认模板";
    public const string HmiTemplateEmpty = "暂无可用模板";
    public const string HmiTemplateConfirm = "确认选择";
    public const string HmiTemplateHint = "为生成的上位机应用选择界面模板";
    public const string HmiTemplatePickerHint = "选择界面模板，将应用到生成的 HMI 应用界面呈现";

    // 轨迹
    public const string Conversation = "对话";
    public const string Trace = "轨迹";
    public const string TraceRounds = "轮次";
    public const string TraceCalls = "调用";
    public const string TraceOutput = "输出";
    public const string TraceTool = "工具";
    public const string TraceSearch = "搜索轨迹";
    public const string TraceEmpty = "暂无轨迹记录";
    public const string TraceEmptyHint = "发送一条消息后即可查看执行轨迹";
    public const string TraceRoundFormat = "第 {0} 轮";
    public const string TraceRoleSystem = "系统";
    public const string TraceRoleUser = "用户";
    public const string TraceRoleContext = "上下文";
    public const string TraceRoleAssistant = "助手";
    public const string TraceRoleReasoning = "思考";
    public const string TraceRoleApproval = "审批";
    public const string TraceRoleError = "错误";
    public const string SystemPromptInitial = "初始系统提示词";
    public const string ContextSessionReminderFormat = "<system-reminder> 当前会话：{0} · 工作区：{1} · 模型：{2}</system-reminder>";
    public const string ContextSkillsReminder = "<system-reminder> 已加载技能：复用既有组件、样式与接口，遵循分层架构约束。</system-reminder>";
    public const string TraceRefresh = "刷新轨迹";
    public const string TraceClearSearch = "清空搜索";
    public const string TraceStatsFormat = "共 {0} 轮次 · {1} 次调用";
    public const string TraceLegend = "输出 / 工具 占比";
    public const string TraceExpand = "展开";
    public const string TraceCollapse = "折叠";
}
