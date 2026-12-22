using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace HmiBuilder.ViewModels;

/// <summary>
/// 服务商选项（设置页服务商卡片列表项）：自带「设为当前 / 编辑 / 删除」命令，避免子项模板反向查找父级 VM。
/// </summary>
public partial class ProviderOptionViewModel : ViewModelBase
{
    private readonly Action<ProviderOptionViewModel> _activate;
    private readonly Action<ProviderOptionViewModel> _edit;
    private readonly Action<ProviderOptionViewModel> _remove;

    /// <summary>服务商 Id。</summary>
    public string Id { get; }

    /// <summary>显示名。</summary>
    public string Name { get; }

    /// <summary>接口地址（可为空）。</summary>
    public string? BaseUrl { get; }

    /// <summary>默认模型 Id（可为空）。</summary>
    public string? DefaultModelId { get; }

    /// <summary>是否当前生效（驱动勾选图标 / 选中样式）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotCurrent))]
    private bool _isCurrent;

    /// <summary>是否为内置服务商（内置项不可删除）。</summary>
    public bool IsBuiltIn => string.Equals(Id, "deepseek", StringComparison.Ordinal);

    /// <summary>是否可删除（内置项不可删除）。</summary>
    public bool IsDeletable => !IsBuiltIn;

    /// <summary>是否非当前（用于「设为当前」按钮可见性）。</summary>
    public bool IsNotCurrent => !IsCurrent;

    /// <summary>是否有接口地址（用于 BaseUrl 行可见性）。</summary>
    public bool HasBaseUrl => !string.IsNullOrWhiteSpace(BaseUrl);

    /// <summary>构造。</summary>
    public ProviderOptionViewModel(
        string id,
        string name,
        string? baseUrl,
        string? defaultModelId,
        bool isCurrent,
        Action<ProviderOptionViewModel> activate,
        Action<ProviderOptionViewModel> edit,
        Action<ProviderOptionViewModel> remove)
    {
        Id = id;
        Name = name;
        BaseUrl = baseUrl;
        DefaultModelId = defaultModelId;
        _isCurrent = isCurrent;
        _activate = activate;
        _edit = edit;
        _remove = remove;
    }

    /// <summary>设为当前生效。</summary>
    [RelayCommand]
    private void Activate()
    {
        _activate(this);
    }

    /// <summary>编辑此服务商。</summary>
    [RelayCommand]
    private void Edit()
    {
        _edit(this);
    }

    /// <summary>删除此服务商。</summary>
    [RelayCommand]
    private void Remove()
    {
        _remove(this);
    }
}
