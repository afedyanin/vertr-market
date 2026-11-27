using System.Collections.Concurrent;
using Market.Core.Models;

namespace Market.Infrastructure.Execution;

/// <summary>
/// Buffer for trades that arrived before the
/// <c>OrderId -> StrategyId</c> mapping became known.
/// </summary>
/// <remarks>
/// <para>
/// Each trade is drained exactly once. The race scenario:
/// </para>
/// <list type="number">
/// <item>the trade stream finds no mapping and adds the trade to the buffer;</item>
/// <item>the execution flow publishes the mapping and removes the entry from the buffer;</item>
/// <item>the trade stream re-checks the mapping: if it has appeared, it drains
/// its own <see cref="PendingTradeEntry"/>.</item>
/// </list>
/// <para>
/// Therefore <see cref="Add"/> returns a handle, and <see cref="Drain"/> can
/// drain it regardless of whether the entry is still in the dictionary.
/// </para>
/// </remarks>
public sealed class PendingTradeBuffer
{
    private readonly ConcurrentDictionary<string, PendingTradeEntry> _entries;
    private readonly TimeSpan _ttl;
    private readonly TimeProvider _timeProvider;

    public PendingTradeBuffer(TimeSpan ttl, TimeProvider? timeProvider = null)
    {
        if (ttl <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ttl), ttl, "TTL must be positive.");
        }

        _ttl = ttl;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _entries = new ConcurrentDictionary<string, PendingTradeEntry>(StringComparer.Ordinal);
    }

    /// <summary>Number of orders awaiting a mapping.</summary>
    public int Count => _entries.Count;

    /// <summary>Adds trades and returns a handle for subsequent draining.</summary>
    public PendingTradeEntry Add(string orderId, IEnumerable<MyTrade> trades)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(orderId);
        ArgumentNullException.ThrowIfNull(trades);

        var entry = _entries.GetOrAdd(
            orderId,
            static (_, now) => new PendingTradeEntry(now),
            _timeProvider.GetUtcNow());

        entry.Add(trades);
        return entry;
    }

    /// <summary>
    /// Removes the entry (if it is still in the dictionary) and returns the accumulated trades.
    /// </summary>
    public IReadOnlyList<MyTrade> TryDrain(string orderId, Guid strategyId)
    {
        if (!_entries.TryRemove(orderId, out var entry))
        {
            return [];
        }

        return Drain(entry, strategyId);
    }

    /// <summary>
    /// Drains a specific handle even if the entry has already been removed from the dictionary.
    /// </summary>
    public IReadOnlyList<MyTrade> Drain(PendingTradeEntry entry, Guid strategyId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Drain(strategyId);
    }

    /// <summary>
    /// Removes entries older than the TTL and returns the number of dropped trades.
    /// Needed for trades on orders unknown to the service (manual orders,
    /// other systems on the same account).
    /// </summary>
    public int PurgeExpired()
    {
        var now = _timeProvider.GetUtcNow();
        var dropped = 0;

        foreach (var pair in _entries)
        {
            if (now - pair.Value.CreatedAt < _ttl)
            {
                continue;
            }

            if (_entries.TryRemove(pair.Key, out var entry))
            {
                dropped += entry.Count;
            }
        }

        return dropped;
    }
}
