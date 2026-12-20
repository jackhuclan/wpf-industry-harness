using DshUiClone.Core.Errors;
using DshUiClone.Core.Mock;
using DshUiClone.Core.Models;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace DshUiClone.Tests.Core;

/// <summary>Core 契约测试：bootstrap 形状、会话 CRUD / 排序 / 标题、错误码、TurnRunning 与设置校验。</summary>
public class BackendContractTests
{
    private static ScriptedHarnessBackend CreateBackend(TimeProvider? time = null, ScriptedBackendOptions? options = null)
    {
        return new ScriptedHarnessBackend(time ?? TimeProvider.System, options ?? new ScriptedBackendOptions { ChunkDelayMs = 0 });
    }

    [Fact]
    public async Task Bootstrap_Shape_MatchesSeed()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        BootstrapDto boot = await backend.GetBootstrapAsync();

        Assert.Equal("本地用户", boot.UserName);
        Assert.Equal("ws_default", boot.ActiveWorkspaceId);
        WorkspaceDto workspace = Assert.Single(boot.Workspaces);
        Assert.Equal("工作区", workspace.Name);
        Assert.Equal(2, boot.Models.Count);
        Assert.Contains(boot.Models, m => m.Id == "deepseek-v3" && !m.Reasoning);
        Assert.Contains(boot.Models, m => m.Id == "deepseek-r1" && m.Reasoning);
        Assert.Equal(ThemeMode.Light, boot.Settings.Theme);
        Assert.Equal(14, boot.Settings.ContentFontSize);
        Assert.Equal("deepseek-v3", boot.Settings.ModelId);
        Assert.Empty(await backend.ListSessionsAsync());
    }

    [Fact]
    public async Task CreateSession_Defaults_And_BadWorkspace_ThrowsBadRequest()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        SessionDto session = await backend.CreateSessionAsync();

        Assert.Equal("新会话", session.Title);
        Assert.Equal(SessionStatus.Idle, session.Status);
        Assert.Equal("ws_default", session.WorkspaceId);

        HarnessException ex = await Assert.ThrowsAsync<HarnessException>(() => backend.CreateSessionAsync("ws_missing"));
        Assert.Equal(HarnessErrorCode.BadRequest, ex.Code);
    }

    [Fact]
    public async Task ListSessions_OrderedByUpdatedAtDescending_WithFakeTime()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2025, 1, 1, 8, 0, 0, TimeSpan.Zero));
        ScriptedHarnessBackend backend = CreateBackend(time);
        SessionDto first = await backend.CreateSessionAsync();
        time.Advance(TimeSpan.FromMinutes(1));
        SessionDto second = await backend.CreateSessionAsync();
        time.Advance(TimeSpan.FromMinutes(1));
        SessionDto third = await backend.CreateSessionAsync();

        IReadOnlyList<SessionDto> sessions = await backend.ListSessionsAsync();
        Assert.Equal([third.Id, second.Id, first.Id], sessions.Select(s => s.Id).ToArray());

        IReadOnlyList<SessionDto> otherWorkspace = await backend.ListSessionsAsync("ws_other");
        Assert.Empty(otherWorkspace);
    }

    [Fact]
    public async Task Get_Rename_Delete_NotFound_And_Validation()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        HarnessException getMissing = await Assert.ThrowsAsync<HarnessException>(() => backend.GetSessionAsync("s_missing"));
        Assert.Equal(HarnessErrorCode.NotFound, getMissing.Code);

        HarnessException deleteMissing = await Assert.ThrowsAsync<HarnessException>(() => backend.DeleteSessionAsync("s_missing"));
        Assert.Equal(HarnessErrorCode.NotFound, deleteMissing.Code);

        SessionDto session = await backend.CreateSessionAsync();
        HarnessException blank = await Assert.ThrowsAsync<HarnessException>(() => backend.RenameSessionAsync(session.Id, "   "));
        Assert.Equal(HarnessErrorCode.BadRequest, blank.Code);
        HarnessException tooLong = await Assert.ThrowsAsync<HarnessException>(() => backend.RenameSessionAsync(session.Id, new string('长', 201)));
        Assert.Equal(HarnessErrorCode.BadRequest, tooLong.Code);

        SessionDto renamed = await backend.RenameSessionAsync(session.Id, "重命名后的会话");
        Assert.Equal("重命名后的会话", renamed.Title);

        await backend.DeleteSessionAsync(session.Id);
        Assert.Empty(await backend.ListSessionsAsync());
    }

    [Fact]
    public async Task SendMessage_Whitespace_ThrowsBadRequest_And_MissingSession_NotFound()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        SessionDto session = await backend.CreateSessionAsync();

        HarnessException blank = await Assert.ThrowsAsync<HarnessException>(() => backend.SendMessageAsync(session.Id, "   "));
        Assert.Equal(HarnessErrorCode.BadRequest, blank.Code);

        HarnessException missing = await Assert.ThrowsAsync<HarnessException>(() => backend.SendMessageAsync("s_missing", "你好"));
        Assert.Equal(HarnessErrorCode.NotFound, missing.Code);
    }

    [Fact]
    public async Task SendMessage_WhileRunning_ThrowsTurnRunning()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2025, 1, 1, 8, 0, 0, TimeSpan.Zero));
        ScriptedHarnessBackend backend = CreateBackend(time, new ScriptedBackendOptions { ChunkDelayMs = 1 });
        SessionDto session = await backend.CreateSessionAsync();

        TurnHandleDto handle = await backend.SendMessageAsync(session.Id, "第一条消息");
        HarnessException running = await Assert.ThrowsAsync<HarnessException>(() => backend.SendMessageAsync(session.Id, "第二条消息"));
        Assert.Equal(HarnessErrorCode.TurnRunning, running.Code);

        await backend.StopTurnAsync(handle.TurnId);
    }

    [Fact]
    public async Task FirstUserMessage_UpdatesDefaultTitle_TruncatedTo24Chars()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2025, 1, 1, 8, 0, 0, TimeSpan.Zero));
        ScriptedHarnessBackend backend = CreateBackend(time, new ScriptedBackendOptions { ChunkDelayMs = 1 });
        SessionDto session = await backend.CreateSessionAsync();
        const string text = "请帮我复刻一个非常非常长的界面标题用于测试截断逻辑是否正确生效";

        TurnHandleDto handle = await backend.SendMessageAsync(session.Id, text);
        SessionDetailDto detail = await backend.GetSessionAsync(session.Id);

        Assert.Equal(text[..24], detail.Session.Title);
        Assert.True(detail.Nodes.Count >= 2);
        Assert.Equal(NodeRole.User, detail.Nodes[0].Role);
        Assert.Equal(text, detail.Nodes[0].Text);
        await backend.StopTurnAsync(handle.TurnId);
    }

    [Fact]
    public async Task UpdateSettings_Validation_And_PartialPatch()
    {
        ScriptedHarnessBackend backend = CreateBackend();

        Assert.Equal(HarnessErrorCode.BadRequest, (await Assert.ThrowsAsync<HarnessException>(() => backend.UpdateSettingsAsync(new SettingsPatch(ContentFontSize: 9)))).Code);
        Assert.Equal(HarnessErrorCode.BadRequest, (await Assert.ThrowsAsync<HarnessException>(() => backend.UpdateSettingsAsync(new SettingsPatch(ContentFontSize: 23)))).Code);
        Assert.Equal(HarnessErrorCode.BadRequest, (await Assert.ThrowsAsync<HarnessException>(() => backend.UpdateSettingsAsync(new SettingsPatch(ModelId: "unknown-model")))).Code);
        Assert.Equal(HarnessErrorCode.BadRequest, (await Assert.ThrowsAsync<HarnessException>(() => backend.UpdateSettingsAsync(new SettingsPatch(Theme: (ThemeMode)99)))).Code);

        SettingsDto updated = await backend.UpdateSettingsAsync(new SettingsPatch(Theme: ThemeMode.Dark, ContentFontSize: 16));
        Assert.Equal(ThemeMode.Dark, updated.Theme);
        Assert.Equal(16, updated.ContentFontSize);
        Assert.Equal("deepseek-v3", updated.ModelId);

        SettingsDto modelOnly = await backend.UpdateSettingsAsync(new SettingsPatch(ModelId: "deepseek-r1"));
        Assert.Equal(ThemeMode.Dark, modelOnly.Theme);
        Assert.Equal(16, modelOnly.ContentFontSize);
        Assert.Equal("deepseek-r1", modelOnly.ModelId);

        SettingsDto current = await backend.GetSettingsAsync();
        Assert.Equal(modelOnly, current);
    }

    [Fact]
    public async Task SubscribeEvents_NullTurnId_WithoutRunningTurn_EndsEmpty()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        SessionDto session = await backend.CreateSessionAsync();

        var events = new List<DshUiClone.Core.Events.BackendEvent>();
        await foreach (DshUiClone.Core.Events.BackendEvent evt in backend.SubscribeEventsAsync(session.Id))
        {
            events.Add(evt);
        }

        Assert.Empty(events);

        HarnessException missing = await Assert.ThrowsAsync<HarnessException>(() => CollectAsync(backend.SubscribeEventsAsync(session.Id, "t_missing")));
        Assert.Equal(HarnessErrorCode.NotFound, missing.Code);
    }

    private static async Task CollectAsync(IAsyncEnumerable<DshUiClone.Core.Events.BackendEvent> stream)
    {
        await foreach (DshUiClone.Core.Events.BackendEvent _ in stream)
        {
            // 空流 / 抛错：仅触发枚举。
        }
    }
}
