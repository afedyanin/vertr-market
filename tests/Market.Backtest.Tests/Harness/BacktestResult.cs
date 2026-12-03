using Market.Core.Models;
using Market.Core.OrderProcessing;

namespace Market.Backtest.Tests.Harness;

public class BacktestResult
{
    public required AlgoMetadata Algo { get; set; }

    public required Portfolio Portfolio { get; init; }

    public List<PairTradingSignal> Signals { get; init; } = [];

    public List<PostOrderRequest> PostOrderRequests { get; init; } = [];

    public List<PortfolioSnapshot> PositionsHistory { get; init; } = [];
}
