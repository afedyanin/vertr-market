using Market.Core.Models;

namespace Market.BacktestEngine;

/// <summary>
/// Result of a run: the portfolio and basic statistics.
/// </summary>
public sealed record BacktestRunResult(
    Portfolio Portfolio,
    int ProcessedBooks,
    int SignalCount,
    int TradeCount,
    int LiquidationTradeCount);
