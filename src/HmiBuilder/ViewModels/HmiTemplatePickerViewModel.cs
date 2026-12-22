using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HmiBuilder.Core.Hmi.Templates;
using HmiBuilder.Services;

namespace HmiBuilder.ViewModels;

/// <summary>
/// 模板行 VM：承载一个模板的展示信息（截图 / 名称 / 描述 / 类别 / 选中态），
/// 供模板选择弹窗与设置页模板分区共用。
/// </summary>
public partial class HmiTemplateRowViewModel : ViewModelBase
{
    private readonly Action<HmiTemplateRowViewModel> _selected;
    private readonly Func<string?, Bitmap?> _bitmapLoader;

    /// <summary>模板标识。</summary>
    public string TemplateId { get; }

    /// <summary>显示名。</summary>
    public string DisplayName { get; }

    /// <summary>一句话说明。</summary>
    public string Description { get; }

    /// <summary>类别标签（本地化文案）。</summary>
    public string CategoryLabel { get; }

    /// <summary>类别（原始枚举，便于分组）。</summary>
    public HmiTemplateCategory Category { get; }

    /// <summary>截图位图（可能为 null，此时显示占位）。</summary>
    public Bitmap? Screenshot { get; }

    /// <summary>是否选中。</summary>
    [ObservableProperty]
    private bool _isSelected;

    /// <summary>构造。</summary>
    public HmiTemplateRowViewModel(
        IHmiTemplate template,
        string categoryLabel,
        Action<HmiTemplateRowViewModel> selected,
        Func<string?, Bitmap?> bitmapLoader)
    {
        TemplateId = template.TemplateId;
        DisplayName = template.DisplayName;
        Description = template.Description;
        Category = template.Category;
        CategoryLabel = categoryLabel;
        _selected = selected;
        _bitmapLoader = bitmapLoader;
        Screenshot = bitmapLoader(template.ScreenshotPath);
    }

    /// <summary>选中本模板。</summary>
    [RelayCommand]
    private void Select() => _selected(this);
}

/// <summary>
/// 模板选择弹窗 VM：从模板库加载全部模板（按类别分组），展示截图与基本信息，
/// 供客户点选后「应用」或「跳过（用默认模板）」。
///
/// 触发时机：客户在 Agent 需求流程中收集完需求后，编排层弹出本选择器，
/// 让客户直观选择界面模板（决策 D25 + 路线图「界面风格弹窗选择」）。
/// </summary>
public partial class HmiTemplatePickerViewModel : ViewModelBase
{
    private readonly HmiTemplateCatalog _catalog;
    private readonly Func<string?, Bitmap?> _bitmapLoader;

    /// <summary>全部模板行。</summary>
    public ObservableCollection<HmiTemplateRowViewModel> Templates { get; } = [];

    /// <summary>是否无模板。</summary>
    [ObservableProperty]
    private bool _isEmpty;

    /// <summary>当前选中模板 Id（null 表示未选）。</summary>
    [ObservableProperty]
    private string? _selectedTemplateId;

    /// <summary>选择完成事件（携带选定的模板 Id；跳过时为默认模板）。</summary>
    public event EventHandler<string?>? SelectionCompleted;

    /// <summary>构造。</summary>
    public HmiTemplatePickerViewModel(HmiTemplateCatalog catalog, Func<string?, Bitmap?> bitmapLoader)
    {
        _catalog = catalog;
        _bitmapLoader = bitmapLoader;
        Reload();
    }

    /// <summary>重新加载模板列表（进入弹窗时调用）。</summary>
    public void Reload()
    {
        OnUi(() =>
        {
            Templates.Clear();
            foreach (IHmiTemplate template in _catalog.All)
            {
                Templates.Add(new HmiTemplateRowViewModel(template, CategoryLabelOf(template.Category), OnTemplateSelected, _bitmapLoader));
            }

            IsEmpty = Templates.Count == 0;
            SelectedTemplateId = null;
        });
    }

    /// <summary>确认选择：返回当前选中的模板 Id（未选则 null，由调用方回退默认）。</summary>
    [RelayCommand]
    private void Confirm()
    {
        SelectionCompleted?.Invoke(this, SelectedTemplateId);
    }

    /// <summary>跳过：返回 null，由调用方采用默认模板。</summary>
    [RelayCommand]
    private void Skip()
    {
        SelectionCompleted?.Invoke(this, null);
    }

    /// <summary>取消：不改变选择，仅关闭弹窗（返回 null 且标记取消）。</summary>
    [RelayCommand]
    private void Cancel()
    {
        SelectionCompleted?.Invoke(this, null);
    }

    private void OnTemplateSelected(HmiTemplateRowViewModel row)
    {
        foreach (HmiTemplateRowViewModel item in Templates)
        {
            item.IsSelected = ReferenceEquals(item, row);
        }

        SelectedTemplateId = row.TemplateId;
    }

    private static string CategoryLabelOf(HmiTemplateCategory category) =>
        category switch
        {
            HmiTemplateCategory.Scada => Copy.HmiTemplateCategoryScada,
            HmiTemplateCategory.Hmi => Copy.HmiTemplateCategoryHmi,
            _ => Copy.HmiTemplateCategoryUi,
        };
}
