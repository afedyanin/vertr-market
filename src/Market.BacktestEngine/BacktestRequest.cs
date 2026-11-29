using Market.Core.Models;
using Market.Core.Repositories;
using Market.Infrastructure;

namespace Market.BacktestEngine;

/// <summary>
/// Request for an offline run of a strategy.
/// </summary>
public sealed record BacktestRequest(
    IPairTradingAlgo Algo,
    IAsyncEnumerable<OrderBookDepth> Books,
    IStaticDataProvider StaticDataProvider,
    BacktestExecutionOptions ExecutionOptions,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null);
