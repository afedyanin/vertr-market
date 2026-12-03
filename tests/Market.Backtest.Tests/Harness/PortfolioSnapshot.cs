using System.Collections.Immutable;
using Market.Core.Models;

namespace Market.Backtest.Tests.Harness;

public class PortfolioSnapshot
{
    public DateTime Timestamp { get; private set; }

    public long TradingSignalId { get; private set; }

    public ImmutableArray<Position> Positions { get; private set; } = [];

    public static PortfolioSnapshot Create(DateTime timestamp, long tradingSignalId, Portfolio portfolio)
        => new PortfolioSnapshot()
        {
            Timestamp = timestamp,
            TradingSignalId = tradingSignalId,
            Positions = [.. portfolio.Positions.Select(p => p.Clone())]
        };
}
