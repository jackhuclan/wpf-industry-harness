using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HmiBuilder.Core.Mock;
using HmiBuilder.Tests.Support;
using HmiBuilder.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HmiBuilder.Tests.Headless;

/// <summary>模板选择弹窗 Headless 冒烟：从模板库加载 → 弹窗打开/选择/完成 → 回传模板 Id。</summary>
public class HmiTemplatePickerSmokeTests
{
    [AvaloniaFact]
    public async Task TemplatePicker_LoadsTemplates_AndCompletesSelection()
    {
        using ServiceProvider provider = Bootstrapper.Build(
            time: TimeProvider.System,
            options: new ScriptedBackendOptions { ChunkDelayMs = 1 },
            store: new InMemorySettingsStore(),
            clipboard: new NoopClipboardService());
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();

        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();

        HmiTemplatePickerViewModel? picker = shell.TemplatePicker;
        Assert.NotNull(picker);
        Assert.True(picker.Templates.Count > 0, "模板库应加载到至少一个模板");

        // 打开弹窗。
        shell.OpenTemplatePickerCommand.Execute(null);
        Assert.True(shell.IsTemplatePickerOpen);

        // 选中第一个模板并确认。
        HmiTemplateRowViewModel first = picker.Templates[0];
        string? selectedId = null;
        shell.TemplateSelected += (_, id) => selectedId = id;

        first.SelectCommand.Execute(null);
        Assert.Equal(first.TemplateId, picker.SelectedTemplateId);

        picker.ConfirmCommand.Execute(null);
        Assert.False(shell.IsTemplatePickerOpen);
        Assert.Equal(first.TemplateId, selectedId);
    }

    [AvaloniaFact]
    public async Task TemplatePicker_Skip_ReturnsNull_AndCloses()
    {
        using ServiceProvider provider = Bootstrapper.Build(
            time: TimeProvider.System,
            options: new ScriptedBackendOptions { ChunkDelayMs = 1 },
            store: new InMemorySettingsStore(),
            clipboard: new NoopClipboardService());
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();

        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();

        HmiTemplatePickerViewModel? picker = shell.TemplatePicker;
        Assert.NotNull(picker);

        shell.OpenTemplatePickerCommand.Execute(null);
        string? selectedId = "sentinel";
        shell.TemplateSelected += (_, id) => selectedId = id;

        picker.SkipCommand.Execute(null);
        Assert.False(shell.IsTemplatePickerOpen);
        Assert.Null(selectedId);
    }
}
