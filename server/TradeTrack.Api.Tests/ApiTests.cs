using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using TradeTrack.Api.Analysis;

namespace TradeTrack.Api.Tests;

/// <summary>Fake internet: serves Kraken / Binance candles and Groq answers, and counts model calls.</summary>
public class FakeInternet : HttpMessageHandler
{
    private const long Hour = 3_600_000;
    public int GroqCalls;
    public string GroqAction = "BUY";

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var url = request.RequestUri!.ToString();
        string body;
        if (url.StartsWith(GroqClient.Endpoint))
        {
            Interlocked.Increment(ref GroqCalls);
            var content = new JsonObject
            {
                ["action"] = GroqAction, ["explanation"] = "Prices will certainly rise 40% next week.",
                ["conflictingSignals"] = new JsonArray("none at all"), ["uncertainty"] = "medium",
                ["uncertaintyExplanation"] = "very confident", ["risks"] = new JsonArray("no real risk"),
            };
            body = new JsonObject
            {
                ["id"] = "chatcmpl-test-" + GroqCalls, ["model"] = "openai/gpt-oss-20b",
                ["choices"] = new JsonArray(new JsonObject { ["finish_reason"] = "stop", ["message"] = new JsonObject { ["content"] = content.ToJsonString() } }),
            }.ToJsonString();
        }
        else if (url.Contains("api.kraken.com"))
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var rows = new JsonArray();
            for (var i = 0; i < 720; i++)
            {
                var open = (now / Hour * Hour - (719 - i) * Hour) / 1000;
                rows.Add(new JsonArray(open, "1", "1", "1", (60000 + i * 10 + Math.Sin(i) * 50).ToString("F2", System.Globalization.CultureInfo.InvariantCulture), "1", "1", 1));
            }
            var key = url.Contains("PAXGUSD") ? "PAXGUSD" : url.Contains("XBTUSD") ? "XXBTZUSD" : "XETHZUSD";
            body = new JsonObject { ["error"] = new JsonArray(), ["result"] = new JsonObject { [key] = rows, ["last"] = 0 } }.ToJsonString();
        }
        else return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}

/// <summary>Runs the real API in memory against a real SQL Server TEST database.</summary>
public class TradeTrackFactory : WebApplicationFactory<Program>
{
    public const string ConnectionString = "Server=.;Database=TradeTrackDb_Tests;Trusted_Connection=True;TrustServerCertificate=True";
    public FakeInternet Internet { get; } = new();

    public TradeTrackFactory()
    {
        // Fresh database for every test run; migrations recreate it at startup.
        SqlConnection.ClearAllPools();
        using var connection = new SqlConnection(ConnectionString.Replace("TradeTrackDb_Tests", "master"));
        connection.Open();
        using var command = new SqlCommand("IF DB_ID('TradeTrackDb_Tests') IS NOT NULL BEGIN ALTER DATABASE TradeTrackDb_Tests SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE TradeTrackDb_Tests; END", connection);
        command.ExecuteNonQuery();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:TradeTrack", ConnectionString);
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-that-is-long-enough-1234567890");
        builder.UseSetting("Analysis:GroqApiKey", "test-key");
        builder.UseSetting("Analysis:UserDailyLimit", "2");
        builder.UseSetting("Analysis:GlobalDailyLimit", "50");
        builder.UseSetting("Analysis:UserCooldownSeconds", "0");
        builder.ConfigureTestServices(services =>
        {
            services.AddHttpClient(MarketHistoryService.ClientName).ConfigurePrimaryHttpMessageHandler(() => Internet);
            services.AddHttpClient(GroqClient.ClientName).ConfigurePrimaryHttpMessageHandler(() => Internet);
        });
    }
}

public class ApiTests(TradeTrackFactory factory) : IClassFixture<TradeTrackFactory>
{
    private async Task<HttpClient> SignedInClient(string? email = null)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new { email = email ?? $"user{Guid.NewGuid():N}@test.local", password = "Test-pass-123", displayName = "Tester" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var token = (await response.Content.ReadFromJsonAsync<JsonObject>())!["token"]!.GetValue<string>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static object Trade(string? timestamp = null) => new
    {
        instrument = "EUR/USD", direction = "SELL", entryPrice = 1.08, exitPrice = 1.07, positionSize = 1, pnl = 100,
        session = "", strategy = "Breakout", emotion = "Calm", durationMinutes = 5,
        tradeDate = DateTime.Now.ToString("yyyy-MM-dd"), notes = "", isDemo = 0, timestamp,
    };

    [Fact]
    public async Task Health_reports_the_database_connection()
    {
        var health = await factory.CreateClient().GetFromJsonAsync<JsonObject>("/health");
        Assert.Equal("connected", health!["database"]!.GetValue<string>());
        Assert.Equal("set", health["aiKey"]!.GetValue<string>());
        Assert.Equal("openai/gpt-oss-20b", health["model"]!.GetValue<string>());
    }

    [Fact]
    public async Task Protected_endpoints_require_a_token()
    {
        var response = await factory.CreateClient().GetAsync("/api/trades");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Only_one_session_can_be_active_even_with_simultaneous_requests()
    {
        var client = await SignedInClient();
        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => client.PostAsync("/api/sessions", null)));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        var sessions = await client.GetFromJsonAsync<JsonArray>("/api/sessions");
        Assert.Single(sessions!);
    }

    [Fact]
    public async Task Users_cannot_see_or_change_each_others_trades()
    {
        var alice = await SignedInClient();
        var bob = await SignedInClient();
        await alice.PostAsync("/api/sessions", null);
        var created = await (await alice.PostAsJsonAsync("/api/trades", Trade())).Content.ReadFromJsonAsync<JsonObject>();
        var id = created!["id"]!.GetValue<int>();
        var bobsTrades = await bob.GetFromJsonAsync<JsonArray>("/api/trades");
        Assert.DoesNotContain(bobsTrades!, t => t!["id"]!.GetValue<int>() == id);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/trades/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await alice.DeleteAsync($"/api/trades/{id}")).StatusCode);
    }

    [Fact]
    public async Task Trades_must_fall_inside_their_session()
    {
        var client = await SignedInClient();
        await client.PostAsync("/api/sessions", null);
        var before = DateTime.UtcNow.AddHours(-3).ToString("o");
        var response = await client.PostAsJsonAsync("/api/trades", Trade(before));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("within its personal session", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Ending_a_session_records_its_duration_and_allows_the_after_check_in()
    {
        var client = await SignedInClient();
        var session = await (await client.PostAsJsonAsync("/api/sessions", new { checkIn = new { mood = "Nervous", stress = 4, notes = "" } }))
            .Content.ReadFromJsonAsync<JsonObject>();
        var id = session!["id"]!.GetValue<int>();
        var ended = await (await client.PostAsync($"/api/sessions/{id}/end", null)).Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("completed", ended!["status"]!.GetValue<string>());
        Assert.True(ended["duration"]!.GetValue<double>() >= 0);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/sessions/{id}/checkins/after", new { mood = "Calm", stress = 2, notes = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/sessions/{id}/checkins/after", new { mood = "Calm", stress = 2, notes = "" })).StatusCode);
        var checkIns = await client.GetFromJsonAsync<JsonArray>("/api/checkins");
        Assert.Equal(2, checkIns!.Count);
    }

    [Fact]
    public async Task AI_analysis_verifies_the_answer_caches_it_and_enforces_the_user_limit()
    {
        var client = await SignedInClient();
        var callsBefore = factory.Internet.GroqCalls;

        var first = await client.PostAsJsonAsync("/api/analysis", new { source = "kraken", pair = "BTC/USD" });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var body = (await first.Content.ReadFromJsonAsync<JsonObject>())!;
        var proposal = body["proposal"]!.AsObject();
        Assert.False(body["cached"]!.GetValue<bool>());
        Assert.Equal("BUY", proposal["action"]!.GetValue<string>());                      // the model's action is kept
        Assert.StartsWith("Server-verified", proposal["explanation"]!.GetValue<string>()); // its invented prose is not
        Assert.DoesNotContain("40%", proposal.ToJsonString());
        Assert.Equal("Groq", proposal["provider"]!.GetValue<string>());
        Assert.False(proposal.ContainsKey("derivedFrom"));
        Assert.InRange(proposal["observations"]!.GetValue<int>(), 100, 200);

        // Same market again → served from the SQL Server cache, no new model call, no quota used.
        var second = await client.PostAsJsonAsync("/api/analysis", new { source = "kraken", pair = "BTC/USD" });
        Assert.True((await second.Content.ReadFromJsonAsync<JsonObject>())!["cached"]!.GetValue<bool>());
        Assert.Equal(callsBefore + 1, factory.Internet.GroqCalls);

        // Second market uses the 2nd (last) daily model call for this user.
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/analysis", new { source = "kraken", pair = "ETH/USD" })).StatusCode);
        // Third uncached market → daily limit reached, with a Retry-After header.
        var limited = await client.PostAsJsonAsync("/api/analysis", new { source = "binance", pair = "BTC/USDT" });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"));
        Assert.Contains("AI analyses", await limited.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Gold_analysis_uses_the_gold_backed_PAXG_price_and_says_so()
    {
        var client = await SignedInClient();
        var response = await client.PostAsJsonAsync("/api/analysis", new { source = "gold", pair = "XAU/USD" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var proposal = (await response.Content.ReadFromJsonAsync<JsonObject>())!["proposal"]!;
        Assert.Equal("PAXG/USD", proposal["derivedFrom"]!.GetValue<string>());
    }
}
