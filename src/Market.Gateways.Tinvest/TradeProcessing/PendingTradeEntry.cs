using System.Collections.Concurrent;
using Market.Core.Models;

namespace Market.Gateways.Tinvest.TradeProcessing;

/// <summary>
/// Accumulated trades of a single order awaiting publication of the
/// <c>OrderId -> StrategyId</c> mapping.
/// </summary>
/// <remarks>
/// Instances are not created directly: they are returned by <see cref="PendingTradeBuffer.Add"/>
/// so the caller can drain its own handle even after
/// the entry has already been removed from the dictionary.
/// </remarks>
internal sealed class PendingTradeEntry
{
    private readonly ConcurrentQueue<MyTrade> _trades = new();

    internal PendingTradeEntry(DateTimeOffset createdAt)
    {
        CreatedAt = createdAt;
    }

    /// <summary>Creation time of the entry, used for TTL cleanup.</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>Number of trades not yet drained.</summary>
    public int Count => _trades.Count;

    internal void Add(IEnumerable<MyTrade> trades)
    {
        foreach (var trade in trades)
        {
            _trades.Enqueue(trade);
        }
    }

    internal IReadOnlyList<MyTrade> Drain(Guid strategyId, long signalId)
    {
        var drained = new List<MyTrade>(_trades.Count);

        while (_trades.TryDequeue(out var trade))
        {
            drained.Add(trade with { StrategyId = strategyId, SignalSequentialId = signalId });
        }

        return drained;
    }
}
