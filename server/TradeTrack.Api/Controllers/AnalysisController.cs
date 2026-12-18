using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TradeTrack.Api.Analysis;
using TradeTrack.Api.Auth;

namespace TradeTrack.Api.Controllers;

/// <summary>AI market analysis (logged-in users only) and gold history.</summary>
[ApiController]
[Route("api")]
public class AnalysisController(AnalysisService analysis, GoldHistoryService gold) : ControllerBase
{
    /// <summary>Analyse one market. Body: { "source": "kraken", "pair": "BTC/USD" }.</summary>
    [HttpPost("analysis")]
    [Authorize]
    public Task<AnalysisResponse> Analyze(AnalysisRequest request, CancellationToken ct) =>
        analysis.AnalyzeAsync(User.UserId(), request, ct);

    /// <summary>Daily XAU/USD averages for the gold chart (public market data, cached 24 h).</summary>
    [HttpGet("markets/gold/history")]
    [AllowAnonymous]
    public async Task<IActionResult> GoldHistory(CancellationToken ct) => Ok(await gold.GetAsync(ct));
}
