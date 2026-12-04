using Market.Core.Models;
using Market.Core.OrderProcessing;

namespace Market.Gateways.Tinvest.TradeProcessing;

internal sealed class TradesHandler
{
    private static readonly TimeSpan PendingTradesTtl = TimeSpan.FromMinutes(5);

    private readonly IOrderExecutionEngine _orderExecutionEngine;

    private readonly PendingTradeBuffer _pendingTrades = new(PendingTradesTtl);

    public TradesHandler(IOrderExecutionEngine orderExecutionEngine)
    {
        _orderExecutionEngine = orderExecutionEngine;
    }

    public void PublishPendingTrades(string orderId, Guid strategyId, long signalId)
        => _orderExecutionEngine.PublishTrades(_pendingTrades.TryDrain(orderId, strategyId, signalId));

    public void HandleTrades(string orderId, Guid? strategyId, MyTrade[] trades)
    {
        if (strategyId.HasValue)
        {
            _orderExecutionEngine.PublishTrades(trades);
            return;
        }

        var entry = _pendingTrades.Add(orderId, trades);

        (var resolvedStrategyId, var signalId) = _orderExecutionEngine.GetCorrelationData(orderId);
        if (resolvedStrategyId.HasValue && signalId.HasValue)
        {
            _orderExecutionEngine.PublishTrades(_pendingTrades.TryDrain(orderId, resolvedStrategyId.Value, signalId.Value));
            _orderExecutionEngine.PublishTrades(_pendingTrades.Drain(entry, resolvedStrategyId.Value, signalId.Value));
        }
    }

    public int PurgeExpiredTrades() => _pendingTrades.PurgeExpired();
}
