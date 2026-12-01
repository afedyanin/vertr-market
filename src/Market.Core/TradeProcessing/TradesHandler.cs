using Market.Core.Models;
using Market.Core.OrderProcessing;

namespace Market.Core.TradeProcessing;

public class TradesHandler
{
    private static readonly TimeSpan PendingTradesTtl = TimeSpan.FromMinutes(5);

    private readonly IOrderExecutionEngine _orderExecutionEngine;

    private readonly PendingTradeBuffer _pendingTrades = new(PendingTradesTtl);

    public TradesHandler(IOrderExecutionEngine orderExecutionEngine)
    {
        _orderExecutionEngine = orderExecutionEngine;
    }

    public void PublishPendingTrades(string orderId, Guid strategyId)
        => _orderExecutionEngine.PublishTrades(_pendingTrades.TryDrain(orderId, strategyId));

    public void HandleTrades(string orderId, Guid? strategyId, MyTrade[] trades)
    {
        if (strategyId.HasValue)
        {
            _orderExecutionEngine.PublishTrades(trades);
            return;
        }

        var entry = _pendingTrades.Add(orderId, trades);

        if (_orderExecutionEngine.GetStrategyId(orderId) is { } lateResolved)
        {
            _orderExecutionEngine.PublishTrades(_pendingTrades.TryDrain(orderId, lateResolved));
            _orderExecutionEngine.PublishTrades(_pendingTrades.Drain(entry, lateResolved));
        }
    }

    public int PurgeEpiredTrades() => _pendingTrades.PurgeExpired();
}
