using HmiBuilder.Core.Abstractions;
using HmiBuilder.Core.Errors;
using HmiBuilder.Core.Models;
using HmiBuilder.Core.Providers;
using HmiBuilder.Services;
using HmiBuilder.Tests.Support;
using Xunit;

namespace HmiBuilder.Tests.Core;

/// <summary>
/// 服务商注册表单测：内置默认 provider、增删改查校验、切换、密钥脱敏（列表不含明文）、凭据解析与回退。
/// </summary>
public class ProviderRegistryTests
{
    [Fact]
    public async Task BuiltInProvider_IsPresentAndActive_WithoutApiKey()
    {
        var registry = new ProviderRegistry();
        ProviderConfigDto config = await registry.GetProvidersAsync();

        Assert.Equal("deepseek", config.ActiveProviderId);
        ProviderDto builtIn = Assert.Single(config.Providers);
        Assert.Equal("deepseek", builtIn.Id);
        Assert.Equal("DeepSeek-V4.1-Flash", builtIn.Name);
        Assert.True(builtIn.IsCurrent);
        Assert.Equal("http://192.168.3.184:3001/v1", builtIn.BaseUrl);
    }

    [Fact]
    public async Task AddProvider_Validates_And_DoesNotExposeApiKeyInList()
    {
        var registry = new ProviderRegistry();
        ProviderConfigDto added = await registry.AddProviderAsync(
            new ProviderUpsertDto("openai", "OpenAI", "https://api.openai.com", "gpt-4o", "sk-secret-123"));

        Assert.Equal(2, added.Providers.Count);
        ProviderDto openai = Assert.Single(added.Providers, p => p.Id == "openai");
        Assert.Equal("OpenAI", openai.Name);
        Assert.Equal("https://api.openai.com", openai.BaseUrl);
        Assert.Equal("gpt-4o", openai.DefaultModelId);

        // 列表快照绝不含 ApiKey 明文（DTO 无 ApiKey 字段，此处断言序列化快照不泄漏）。
        Assert.DoesNotContain("sk-secret-123", System.Text.Json.JsonSerializer.Serialize(added));
    }

    [Fact]
    public async Task AddProvider_DuplicateId_ThrowsBadRequest()
    {
        var registry = new ProviderRegistry();
        HarnessException ex = await Assert.ThrowsAsync<HarnessException>(() =>
            registry.AddProviderAsync(new ProviderUpsertDto("deepseek", "Dup", null, null, null)));
        Assert.Equal(HarnessErrorCode.BadRequest, ex.Code);
    }

    [Fact]
    public async Task AddProvider_BlankIdOrName_ThrowsBadRequest()
    {
        var registry = new ProviderRegistry();
        await Assert.ThrowsAsync<HarnessException>(() =>
            registry.AddProviderAsync(new ProviderUpsertDto("  ", "Name", null, null, null)));
        await Assert.ThrowsAsync<HarnessException>(() =>
            registry.AddProviderAsync(new ProviderUpsertDto("x", "  ", null, null, null)));
    }

    [Fact]
    public async Task AddProvider_InvalidBaseUrl_ThrowsBadRequest()
    {
        var registry = new ProviderRegistry();
        await Assert.ThrowsAsync<HarnessException>(() =>
            registry.AddProviderAsync(new ProviderUpsertDto("bad", "Bad", "not-a-url", null, null)));
    }

    [Fact]
    public async Task UpdateProvider_KeepsKeyWhenNull_ClearsWhenEmpty()
    {
        var registry = new ProviderRegistry();
        await registry.AddProviderAsync(new ProviderUpsertDto("openai", "OpenAI", "https://api.openai.com", "gpt-4o", "sk-secret-123"));
        await registry.SetActiveProviderAsync("openai");

        // ApiKey 传 null → 保持原 Key。
        await registry.UpdateProviderAsync(new ProviderUpsertDto("openai", "OpenAI2", "https://api.openai.com", "gpt-4o-mini", null));
        ProviderCredential? afterKeep = await registry.ResolveActiveCredentialAsync();
        Assert.NotNull(afterKeep);
        Assert.Equal("sk-secret-123", afterKeep!.ApiKey);
        Assert.Equal("https://api.openai.com", afterKeep.BaseUrl);

        // ApiKey 传空串 → 清空 Key；openai 非内置、无环境变量 → null。
        await registry.UpdateProviderAsync(new ProviderUpsertDto("openai", "OpenAI2", "https://api.openai.com", "gpt-4o-mini", string.Empty));
        Assert.Null(await registry.ResolveActiveCredentialAsync());
    }

    [Fact]
    public async Task SetActive_Unknown_ThrowsNotFound_And_ActiveProvider_CannotRemove()
    {
        var registry = new ProviderRegistry();
        await Assert.ThrowsAsync<HarnessException>(() => registry.SetActiveProviderAsync("missing"));

        await registry.AddProviderAsync(new ProviderUpsertDto("openai", "OpenAI", "https://api.openai.com", "gpt-4o", "sk-1"));
        await registry.SetActiveProviderAsync("openai");

        HarnessException removeActive = await Assert.ThrowsAsync<HarnessException>(() => registry.RemoveProviderAsync("openai"));
        Assert.Equal(HarnessErrorCode.BadRequest, removeActive.Code);
        Assert.Contains("不可删除", removeActive.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remove_BuiltInProvider_ThrowsBadRequest()
    {
        var registry = new ProviderRegistry();
        HarnessException ex = await Assert.ThrowsAsync<HarnessException>(() => registry.RemoveProviderAsync("deepseek"));
        Assert.Equal(HarnessErrorCode.BadRequest, ex.Code);
    }

    [Fact]
    public async Task Load_And_Export_RoundTrips_IncludingApiKey()
    {
        var registry = new ProviderRegistry();
        registry.Load(
            [
                new ProviderPersistedEntry("openai", "OpenAI", "https://api.openai.com", "gpt-4o", "sk-abc"),
                new ProviderPersistedEntry("azure", "Azure", "https://x.openai.azure.com", null, null),
            ],
            "openai");

        ProviderConfigDto config = await registry.GetProvidersAsync();
        Assert.Equal("openai", config.ActiveProviderId);
        Assert.Equal(3, config.Providers.Count);

        (IReadOnlyList<ProviderPersistedEntry> entries, string activeId) = registry.Export();
        Assert.Equal("openai", activeId);
        ProviderPersistedEntry openai = Assert.Single(entries, e => e.Id == "openai");
        Assert.Equal("sk-abc", openai.ApiKey); // Export 含明文，仅落盘用途。
    }

    [Fact]
    public async Task ResolveActiveCredential_FallsBackToEnvForBuiltIn()
    {
        // 内置 provider 无 Key 且无回退源 → null。
        var registry = new ProviderRegistry(() => null);
        Assert.Null(await registry.ResolveActiveCredentialAsync());

        // 注入回退源 → 内置 provider 回退到该值。
        var registry2 = new ProviderRegistry(() => "env-key-123");
        ProviderCredential? credential = await registry2.ResolveActiveCredentialAsync();
        Assert.NotNull(credential);
        Assert.Equal("env-key-123", credential!.ApiKey);
        Assert.Equal("deepseek", credential.ProviderId);
        Assert.Equal("http://192.168.3.184:3001/v1", credential.BaseUrl);
    }
}

/// <summary>ProviderCoordinator 单测：回灌、持久化、事件通知、删除当前项回退。</summary>
public class ProviderCoordinatorTests
{
    [Fact]
    public async Task Initialize_WithoutLocal_KeepsBuiltIn_AndPersists()
    {
        var store = new InMemoryProviderStore();
        var coordinator = new ProviderCoordinator(new ProviderRegistry(), store);

        await coordinator.InitializeAsync();

        Assert.Equal("deepseek", coordinator.Current.ActiveProviderId);
        Assert.Single(coordinator.Current.Providers);
        Assert.NotNull(store.Entries);
        Assert.Equal("deepseek", store.ActiveProviderId);
    }

    [Fact]
    public async Task Initialize_WithLocal_LoadsIntoRegistry()
    {
        var store = new InMemoryProviderStore
        {
            Entries = [new ProviderPersistedEntry("openai", "OpenAI", "https://api.openai.com", "gpt-4o", "sk-1")],
            ActiveProviderId = "openai",
        };
        var coordinator = new ProviderCoordinator(new ProviderRegistry(), store);

        await coordinator.InitializeAsync();

        Assert.Equal("openai", coordinator.Current.ActiveProviderId);
        Assert.Equal(2, coordinator.Current.Providers.Count);
    }

    [Fact]
    public async Task Add_Persists_And_RaisesChanged()
    {
        var store = new InMemoryProviderStore();
        var coordinator = new ProviderCoordinator(new ProviderRegistry(), store);
        await coordinator.InitializeAsync();
        int changed = 0;
        coordinator.Changed += (_, _) => changed++;

        await coordinator.AddAsync(new ProviderUpsertDto("openai", "OpenAI", "https://api.openai.com", "gpt-4o", "sk-1"));

        Assert.Equal(1, changed);
        Assert.Equal(2, coordinator.Current.Providers.Count);
        Assert.NotNull(store.Entries);
        Assert.Contains(store.Entries!, e => e.Id == "openai" && e.ApiKey == "sk-1");
    }

    [Fact]
    public async Task SetActive_SwitchesAndPersistsActiveId()
    {
        var store = new InMemoryProviderStore();
        var coordinator = new ProviderCoordinator(new ProviderRegistry(), store);
        await coordinator.InitializeAsync();
        await coordinator.AddAsync(new ProviderUpsertDto("openai", "OpenAI", "https://api.openai.com", "gpt-4o", "sk-1"));

        await coordinator.SetActiveAsync("openai");

        Assert.Equal("openai", coordinator.Current.ActiveProviderId);
        Assert.Equal("openai", store.ActiveProviderId);
        Assert.Contains(coordinator.Current.Providers, p => p.Id == "openai" && p.IsCurrent);
    }

    [Fact]
    public void JsonProviderStore_RoundTrips_And_RejectsCorrupt()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dsh-providers-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new JsonProviderStore(dir);
            Assert.Null(store.Load());
            Assert.EndsWith("providers.json", store.FilePath, StringComparison.Ordinal);

            store.Save(
                [
                    new ProviderPersistedEntry("openai", "OpenAI", "https://api.openai.com", "gpt-4o", "sk-xyz"),
                ],
                "openai");

            var loaded = store.Load();
            Assert.NotNull(loaded);
            Assert.Equal("openai", loaded!.Value.ActiveProviderId);
            ProviderPersistedEntry entry = Assert.Single(loaded.Value.Entries);
            Assert.Equal("sk-xyz", entry.ApiKey);

            // 损坏载荷 → null。
            File.WriteAllText(store.FilePath, "{ not json");
            Assert.Null(store.Load());
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
