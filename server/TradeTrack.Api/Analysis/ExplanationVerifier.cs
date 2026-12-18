namespace TradeTrack.Api.Analysis;

/// <summary>
/// Anti-hallucination guard (ported from backend/explanationValidation.ts).
/// Free-form AI prose cannot be proven true, so the user only ever sees facts the server computed itself.
/// The model's genuine contribution that is kept is the action: BUY, SELL or WAIT.
/// </summary>
public static class ExplanationVerifier
{
    private static int Direction(double a, double b) => a > b ? 1 : a < b ? -1 : 0;
    private static string Relation(double a, double b) => a > b ? "above" : a < b ? "below" : "equal to";

    public static ModelProposal FactualNarrative(IndicatorSet i)
    {
        var m = i.Macd;
        double[] values = [i.Sma20, i.Sma50, i.Ema20, i.Ema50, i.Rsi14, m.Line, m.Signal, m.Histogram];
        if (values.Any(v => !double.IsFinite(v)) || new[] { i.Sma20, i.Sma50, i.Ema20, i.Ema50 }.Any(v => v <= 0)
            || i.Rsi14 is < 0 or > 100 || m.Fast != 12 || m.Slow != 26 || m.SignalPeriod != 9 || m.Histogram != m.Line - m.Signal)
            throw new ArgumentException("Cannot verify narrative against invalid indicators.");

        (string Name, int Value)[] comparisons =
        [
            ("SMA20/SMA50", Direction(i.Sma20, i.Sma50)),
            ("EMA20/EMA50", Direction(i.Ema20, i.Ema50)),
            ("MACD line/signal", Direction(m.Line, m.Signal)),
        ];
        var conflicts = new List<string>();
        for (var a = 0; a < comparisons.Length; a++)
            for (var b = a + 1; b < comparisons.Length; b++)
                if (comparisons[a].Value * comparisons[b].Value == -1)
                    conflicts.Add($"{comparisons[a].Name} and {comparisons[b].Name} have opposite comparison directions. This alone does not establish a trading decision.");
        if (conflicts.Count == 0)
            conflicts.Add("No opposite directions appear among the SMA20/SMA50, EMA20/EMA50 and MACD line/signal comparisons. This does not confirm a trade.");

        var histogram = m.Histogram > 0 ? "positive" : m.Histogram < 0 ? "negative" : "zero";
        return new ModelProposal(
            Action: "WAIT",
            Explanation: "Server-verified indicator facts (server-generated summary; unverified model prose is not displayed): "
                + $"SMA20 is {Relation(i.Sma20, i.Sma50)} SMA50. EMA20 is {Relation(i.Ema20, i.Ema50)} EMA50. "
                + $"MACD line is {Relation(m.Line, m.Signal)} its signal line and {Relation(m.Line, 0)} zero. "
                + $"MACD histogram is {histogram}. "
                + $"RSI14 is {Relation(i.Rsi14, 30)} 30, {Relation(i.Rsi14, 50)} 50 and {Relation(i.Rsi14, 70)} 70. "
                + "These current-value comparisons do not establish a crossover or validate the model-generated action.",
            ConflictingSignals: [.. conflicts],
            Uncertainty: "high",
            UncertaintyExplanation: "Only supplied historical observations and calculated indicators were checked. Free-form model reasoning cannot be verified deterministically and is replaced with factual server wording. The proposed action remains model-generated and may be wrong.",
            Risks:
            [
                "Historical indicators do not predict or guarantee future returns.",
                "No news, order book, fundamentals or personal circumstances were evaluated. Reference-rate analysis is not a live trading signal.",
                "This educational proposal is not an execution instruction. No trades are placed.",
            ]);
    }

    /// <summary>Keeps the model's action; replaces every prose field unless it matches the verified facts exactly.</summary>
    public static ModelProposal Verify(ModelProposal proposal, IndicatorSet indicators)
    {
        var facts = FactualNarrative(indicators);
        var matches = proposal.Explanation == facts.Explanation && proposal.Uncertainty == facts.Uncertainty
            && proposal.UncertaintyExplanation == facts.UncertaintyExplanation
            && proposal.ConflictingSignals.SequenceEqual(facts.ConflictingSignals) && proposal.Risks.SequenceEqual(facts.Risks);
        return matches ? proposal : facts with { Action = proposal.Action };
    }
}
