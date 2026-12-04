namespace Market.Backtest.Tests.Harness;

public sealed record BacktestExecutionOptions
{
    /// <summary>
    /// Slippage in percent (0.1 = 0.1%). Applied to every level price:
    /// buys become more expensive, sells become cheaper.
    /// </summary>
    public double SlippagePercent { get; init; }

    /// <summary>
    /// Commission in percent of the trade volume (0.05 = 0.05%).
    /// Returned as a separate CommissionEntry.
    /// </summary>
    public double CommissionPercent { get; init; }

    /// <summary>
    /// Maximum quantity of a single trade. <c>0</c> means the level fill is not split.
    /// </summary>
    public int MaxTradeQty { get; init; }

    /// <summary>
    /// Share of the available level volume that an order may take, within the
    /// <c>(0, 1]</c> range. A value below one emulates partial fills caused by
    /// liquidity competition.
    /// </summary>
    public double MaxLevelParticipation { get; init; } = 1.0;

    public DateTime? From { get; init; }

    public DateTime? To { get; init; }
}
