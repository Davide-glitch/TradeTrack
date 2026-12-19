using TradeTrack.Api.Analysis;
using TradeTrack.Api.Contracts;
using Xunit;

namespace TradeTrack.Api.Tests;

public class AiProviderTests
{
    [Fact]
    public void Switching_the_AI_provider_is_one_setting()
    {
        // Without a Providers section, Groq is used.
        Assert.Equal(GroqClient.Endpoint, new AnalysisOptions().Active.Endpoint);

        var options = new AnalysisOptions
        {
            Providers =
            {
                ["Groq"] = new AiProvider { Endpoint = GroqClient.Endpoint, Model = "openai/gpt-oss-20b", NeedsKey = true },
                ["Local"] = new AiProvider { Endpoint = "http://localhost:11434/v1/chat/completions", Model = "qwen3:8b", NeedsKey = false },
            },
        };
        Assert.Equal("openai/gpt-oss-20b", options.Model);

        options.Provider = "Local";
        Assert.Equal("qwen3:8b", options.Model);
        Assert.False(options.Active.NeedsKey);
        Assert.StartsWith("http://localhost:11434/", options.Active.Endpoint);

        // The app can choose the model per request; unknown names are refused.
        Assert.Equal("Local", options.Resolve(null).Name);
        Assert.Equal("Groq", options.Resolve("groq").Name);
        Assert.Throws<ApiError>(() => options.Resolve("Unknown"));
    }
}
