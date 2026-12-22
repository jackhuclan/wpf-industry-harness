using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace HmiBuilder.ViewModels;

/// <summary>
/// 模型选项（模型菜单与设置页模型单选共用）：自带选择命令，避免子项模板反向查找父级 VM。
/// </summary>
public partial class ModelOptionViewModel : ViewModelBase
{
    private readonly Action<ModelOptionViewModel> _select;

    /// <summary>模型 Id。</summary>
    public string Id { get; }

    /// <summary>显示名。</summary>
    public string Label { get; }

    /// <summary>提供方。</summary>
    public string Provider { get; }

    /// <summary>是否当前选中（驱动勾选图标 / 选中样式）。</summary>
    [ObservableProperty]
    private bool _isSelected;

    /// <summary>构造。</summary>
    public ModelOptionViewModel(string id, string label, string provider, Action<ModelOptionViewModel> select, bool isSelected = false)
    {
        Id = id;
        Label = label;
        Provider = provider;
        _select = select;
        _isSelected = isSelected;
    }

    /// <summary>点击选项：回调父 VM 执行选择。</summary>
    [RelayCommand]
    private void Select()
    {
        _select(this);
    }
}
