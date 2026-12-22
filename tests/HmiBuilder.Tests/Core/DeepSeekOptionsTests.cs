using HmiBuilder.Core.DeepSeek;
using Xunit;

namespace HmiBuilder.Tests.Core;

/// <summary>DeepSeekOptions 模型映射单测：官方别名兼容转换，自定义/内网模型原样透传。</summary>
public class DeepSeekOptionsTests
{
    [Theory]
    [InlineData("deepseek-v4.1-flash", "deepseek-v4.1-flash")]
    [InlineData("gpt-4o", "gpt-4o")]
    [InlineData("deepseek-v3", "deepseek-chat")]
    [InlineData("deepseek-r1", "deepseek-reasoner")]
    [InlineData("  deepseek-v4.1-flash  ", "deepseek-v4.1-flash")]
    public void ResolveApiModel_MapsOfficialAliases_AndPassesThroughCustomModels(string modelId, string expected)
    {
        Assert.Equal(expected, DeepSeekOptions.ResolveApiModel(modelId));
    }

    [Fact]
    public void ResolveApiModel_Blank_ReturnsDefaultModel()
    {
        Assert.Equal(DeepSeekOptions.DefaultModelId, DeepSeekOptions.ResolveApiModel(null));
        Assert.Equal(DeepSeekOptions.DefaultModelId, DeepSeekOptions.ResolveApiModel("   "));
    }
}
