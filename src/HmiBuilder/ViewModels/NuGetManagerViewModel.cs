using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HmiBuilder.Core.Hmi.Assembly;
using HmiBuilder.Services;

namespace HmiBuilder.ViewModels;

/// <summary>NuGet 源行 VM：展示一个源并承载编辑 / 删除 / 启停操作。</summary>
public partial class NuGetSourceRowViewModel : ViewModelBase
{
    private readonly Action<NuGetSourceRowViewModel> _editRequested;
    private readonly Action<NuGetSourceRowViewModel> _deleteRequested;
    private readonly Func<NuGetSourceRowViewModel, bool, Task> _setEnabledAsync;

    /// <summary>源 Id。</summary>
    public string Id { get; }

    /// <summary>源名称。</summary>
    [ObservableProperty]
    private string _name;

    /// <summary>源地址。</summary>
    [ObservableProperty]
    private string _sourceUrl;

    /// <summary>是否启用。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EnableLabel))]
    private bool _isEnabled;

    /// <summary>启用开关文案。</summary>
    public string EnableLabel => IsEnabled ? Copy.NuGetSourceDisable : Copy.NuGetSourceEnable;

    /// <summary>构造。</summary>
    public NuGetSourceRowViewModel(
        string id,
        string name,
        string sourceUrl,
        bool isEnabled,
        Action<NuGetSourceRowViewModel> editRequested,
        Action<NuGetSourceRowViewModel> deleteRequested,
        Func<NuGetSourceRowViewModel, bool, Task> setEnabledAsync)
    {
        Id = id;
        _name = name;
        _sourceUrl = sourceUrl;
        _isEnabled = isEnabled;
        _editRequested = editRequested;
        _deleteRequested = deleteRequested;
        _setEnabledAsync = setEnabledAsync;
    }

    /// <summary>同步后端数据（编辑/启停后回填）。</summary>
    public void SyncFrom(NuGetSource source)
    {
        Name = source.Name;
        SourceUrl = source.SourceUrl;
        IsEnabled = source.Enabled;
    }

    /// <summary>编辑。</summary>
    [RelayCommand]
    private void Edit() => _editRequested(this);

    /// <summary>删除。</summary>
    [RelayCommand]
    private void Delete() => _deleteRequested(this);

    /// <summary>切换启用态。</summary>
    [RelayCommand]
    private Task ToggleEnabledAsync() => _setEnabledAsync(this, !IsEnabled);
}

/// <summary>NuGet 包搜索结果行 VM。</summary>
public partial class NuGetPackageRowViewModel : ViewModelBase
{
    private readonly Action<NuGetPackageRowViewModel> _selected;

    /// <summary>包 ID。</summary>
    public string Id { get; }

    /// <summary>最新稳定版本（列表展示）。</summary>
    [ObservableProperty]
    private string _version;

    /// <summary>作者。</summary>
    public string? Authors { get; }

    /// <summary>描述。</summary>
    public string? Description { get; }

    /// <summary>来源 Id。</summary>
    public string SourceId { get; }

    /// <summary>是否选中。</summary>
    [ObservableProperty]
    private bool _isSelected;

    /// <summary>构造。</summary>
    public NuGetPackageRowViewModel(NuGetPackageInfo info, Action<NuGetPackageRowViewModel> selected)
    {
        Id = info.Id;
        _version = info.Version;
        Authors = info.Authors;
        Description = info.Description;
        SourceId = info.SourceId;
        _selected = selected;
    }

    /// <summary>选中。</summary>
    [RelayCommand]
    private void Select() => _selected(this);
}

/// <summary>
/// NuGet 包管理页 VM：源管理（增删改、启停）+ 按关键字搜索包、列版本、下载指定版本到 packages 目录。
/// 状态反馈（就绪/搜索中/下载中/结果/错误）与错误处理（HarnessException 风格的领域校验 + 网络失败提示）。
/// </summary>
public partial class NuGetManagerViewModel : ViewModelBase
{
    private readonly NuGetSourceManager _sourceManager;
    private readonly NuGetPackageManager _packageManager;
    private readonly INuGetSourceStore _sourceStore;

    /// <summary>源列表。</summary>
    public ObservableCollection<NuGetSourceRowViewModel> Sources { get; } = [];

    /// <summary>搜索结果列表。</summary>
    public ObservableCollection<NuGetPackageRowViewModel> SearchResults { get; } = [];

    /// <summary>当前选中包的可用版本列表。</summary>
    public ObservableCollection<string> Versions { get; } = [];

    /// <summary>搜索关键字。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSearch))]
    private string _searchKeyword = string.Empty;

    /// <summary>是否包含预发布版本。</summary>
    [ObservableProperty]
    private bool _includePrerelease;

    /// <summary>当前选中版本。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDownload))]
    private string? _selectedVersion;

    /// <summary>是否搜索中。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isSearching;

    /// <summary>是否下载中。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyPropertyChangedFor(nameof(CanDownload))]
    private bool _isDownloading;

    /// <summary>是否无搜索结果。</summary>
    [ObservableProperty]
    private bool _isEmptyResult;

    /// <summary>状态反馈文案。</summary>
    [ObservableProperty]
    private string _statusMessage = Copy.NuGetIdle;

    /// <summary>错误提示。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    /// <summary>下载目录路径。</summary>
    public string TargetDirectory { get; }

    /// <summary>当前选中包 ID（下载用）。</summary>
    private string? _selectedPackageId;

    /// <summary>是否显示新增源表单。</summary>
    [ObservableProperty]
    private bool _isAddSourceFormVisible;

    /// <summary>新增源表单：名称。</summary>
    [ObservableProperty]
    private string _newSourceName = string.Empty;

    /// <summary>新增源表单：地址。</summary>
    [ObservableProperty]
    private string _newSourceUrl = string.Empty;

    /// <summary>新增源表单：API Key。</summary>
    [ObservableProperty]
    private string _newSourceApiKey = string.Empty;

    /// <summary>是否有错误。</summary>
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>是否有源。</summary>
    public bool HasSources => Sources.Count > 0;

    /// <summary>是否空闲（非搜索/下载中）。</summary>
    public bool IsIdle => !IsSearching && !IsDownloading;

    /// <summary>是否可搜索。</summary>
    public bool CanSearch => !IsSearching && !string.IsNullOrWhiteSpace(SearchKeyword);

    /// <summary>是否可下载。</summary>
    public bool CanDownload => !IsDownloading && !string.IsNullOrWhiteSpace(SelectedVersion);

    /// <summary>请求返回聊天视图（Shell 监听）。</summary>
    public event EventHandler? CloseRequested;

    /// <summary>构造。</summary>
    public NuGetManagerViewModel(NuGetSourceManager sourceManager, NuGetPackageManager packageManager, INuGetSourceStore sourceStore)
    {
        _sourceManager = sourceManager;
        _packageManager = packageManager;
        _sourceStore = sourceStore;
        TargetDirectory = sourceStore is JsonNuGetSourceStore jsonStore
            ? Path.GetDirectoryName(jsonStore.FilePath) ?? string.Empty
            : string.Empty;
    }

    /// <summary>进入页面时刷新源列表。</summary>
    public Task RefreshAsync()
    {
        ReloadSources();
        return Task.CompletedTask;
    }

    /// <summary>返回聊天视图。</summary>
    [RelayCommand]
    private void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>打开新增源表单。</summary>
    [RelayCommand]
    private void ShowAddSourceForm()
    {
        NewSourceName = string.Empty;
        NewSourceUrl = string.Empty;
        NewSourceApiKey = string.Empty;
        IsAddSourceFormVisible = true;
        ErrorMessage = null;
    }

    /// <summary>确认新增源。</summary>
    [RelayCommand]
    private async Task ConfirmAddSourceAsync()
    {
        if (!await AddSourceAsync(NewSourceName, NewSourceUrl, NewSourceApiKey))
        {
            return;
        }

        IsAddSourceFormVisible = false;
    }

    /// <summary>取消新增源。</summary>
    [RelayCommand]
    private void CancelAddSource()
    {
        IsAddSourceFormVisible = false;
        ErrorMessage = null;
    }

    /// <summary>新增源（Shell 层或本页内联表单触发，此处仅刷新）。</summary>
    public void ReloadSources()
    {
        OnUi(() =>
        {
            Sources.Clear();
            foreach (NuGetSource source in _sourceManager.List())
            {
                Sources.Add(CreateSourceRow(source));
            }

            OnPropertyChanged(nameof(HasSources));
        });
    }

    /// <summary>新增源。</summary>
    public Task<bool> AddSourceAsync(string name, string sourceUrl, string? apiKey)
    {
        try
        {
            _sourceManager.Add(name, sourceUrl, apiKey);
            ReloadSources();
            ErrorMessage = null;
            StatusMessage = Copy.NuGetIdle;
            return Task.FromResult(true);
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            return Task.FromResult(false);
        }
    }

    /// <summary>编辑源。</summary>
    public Task<bool> EditSourceAsync(string id, string name, string sourceUrl, string? apiKey)
    {
        try
        {
            _sourceManager.Edit(id, name, sourceUrl, apiKey);
            ReloadSources();
            ErrorMessage = null;
            return Task.FromResult(true);
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            return Task.FromResult(false);
        }
    }

    /// <summary>搜索包。</summary>
    [RelayCommand]
    private async Task SearchAsync()
    {
        if (string.IsNullOrWhiteSpace(SearchKeyword))
        {
            return;
        }

        IsSearching = true;
        ErrorMessage = null;
        StatusMessage = Copy.NuGetSearching;
        SearchResults.Clear();
        Versions.Clear();
        SelectedVersion = null;
        _selectedPackageId = null;

        try
        {
            IReadOnlyList<NuGetPackageInfo> results = await _packageManager.SearchAsync(
                SearchKeyword.Trim(),
                IncludePrerelease);

            await OnUiAsync(() =>
            {
                foreach (NuGetPackageInfo info in results)
                {
                    SearchResults.Add(new NuGetPackageRowViewModel(info, OnPackageSelected));
                }

                IsEmptyResult = SearchResults.Count == 0;
                StatusMessage = IsEmptyResult ? Copy.NuGetNoResult : string.Format(Copy.NuGetDownloadedTipFormat, $"{SearchResults.Count} 个包");
            });
        }
        catch (Exception ex)
        {
            await OnUiAsync(() =>
            {
                ErrorMessage = ex.Message;
                StatusMessage = Copy.NuGetIdle;
                IsEmptyResult = true;
            });
        }
        finally
        {
            IsSearching = false;
        }
    }

    /// <summary>下载选中包。</summary>
    [RelayCommand]
    private async Task DownloadAsync()
    {
        if (_selectedPackageId is null || string.IsNullOrWhiteSpace(SelectedVersion))
        {
            return;
        }

        IsDownloading = true;
        ErrorMessage = null;
        StatusMessage = Copy.NuGetDownloading;
        string packageId = _selectedPackageId;
        string version = SelectedVersion;

        try
        {
            string path = await _packageManager.DownloadAsync(packageId, version);
            await OnUiAsync(() =>
            {
                StatusMessage = string.Format(Copy.NuGetDownloadedTipFormat, path);
            });
        }
        catch (Exception ex)
        {
            await OnUiAsync(() =>
            {
                ErrorMessage = ex.Message;
                StatusMessage = Copy.NuGetIdle;
            });
        }
        finally
        {
            IsDownloading = false;
        }
    }

    private async void OnPackageSelected(NuGetPackageRowViewModel row)
    {
        foreach (NuGetPackageRowViewModel item in SearchResults)
        {
            item.IsSelected = ReferenceEquals(item, row);
        }

        _selectedPackageId = row.Id;
        SelectedVersion = null;
        Versions.Clear();
        ErrorMessage = null;
        StatusMessage = Copy.NuGetIdle;

        try
        {
            IReadOnlyList<string> versions = await _packageManager.ListVersionsAsync(row.Id, IncludePrerelease);
            await OnUiAsync(() =>
            {
                foreach (string version in versions)
                {
                    Versions.Add(version);
                }

                SelectedVersion = versions.FirstOrDefault();
            });
        }
        catch (Exception ex)
        {
            await OnUiAsync(() => ErrorMessage = ex.Message);
        }
    }

    private NuGetSourceRowViewModel CreateSourceRow(NuGetSource source)
    {
        return new NuGetSourceRowViewModel(
            source.Id,
            source.Name,
            source.SourceUrl,
            source.Enabled,
            OnEditSource,
            OnDeleteSource,
            OnSetEnabledAsync);
    }

    private void OnEditSource(NuGetSourceRowViewModel row)
    {
        // 编辑：弹出带预填的输入（由 View 层配合实现；此处预留事件，便于后续接入对话框）。
        EditRequested?.Invoke(this, row);
    }

    private async void OnDeleteSource(NuGetSourceRowViewModel row)
    {
        _sourceManager.Remove(row.Id);
        ReloadSources();
        await Task.CompletedTask;
    }

    private async Task OnSetEnabledAsync(NuGetSourceRowViewModel row, bool enabled)
    {
        try
        {
            NuGetSource updated = _sourceManager.SetEnabled(row.Id, enabled);
            row.SyncFrom(updated);
            ErrorMessage = null;
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }

        await Task.CompletedTask;
    }

    /// <summary>请求编辑源（View 层监听以弹出编辑表单）。</summary>
    public event EventHandler<NuGetSourceRowViewModel>? EditRequested;
}
