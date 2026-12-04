using System.Collections.Concurrent;
using Market.Core.OrderProcessing;

namespace Market.Gateways.Tinvest.OrderProcessing;

internal sealed class OrderRequestHandler
{
    private static readonly TimeSpan OrderMappingTtl = TimeSpan.FromMinutes(15);
    private readonly ILogger _logger;
    private readonly IOrderExecutionEngine _executionEngine;
    private readonly ConcurrentDictionary<Guid, StrategyMapping> _requestId2StrategyId = new();
    private readonly ConcurrentDictionary<string, OrderMapping> _orderId2RequestId = new(StringComparer.Ordinal);

    public OrderRequestHandler(
        IOrderExecutionEngine executionEngine,
        ILoggerFactory loggerFactory)
    {
        _executionEngine = executionEngine;
        _logger = loggerFactory.CreateLogger<OrderRequestHandler>();
    }

    public async Task HandleOrderRequest(PostOrderRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await PostOrder(request, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Cannot post orders. StrategyId={StrategyId}", request.StrategyId);
        }
    }

    public (Guid? strategyId, long? signalId) GetCorrelationData(string orderId)
    {
        if (!_orderId2RequestId.TryGetValue(orderId, out var mapping))
        {
            return (null, null);
        }

        if (!_requestId2StrategyId.TryGetValue(mapping.RequestId, out var strategyMaping))
        {
            return (null, null);
        }

        return (strategyMaping.StrategyId, strategyMaping.SignalSequentialId);
    }

    public void SweepExpiredState()
    {
        var now = DateTimeOffset.UtcNow;

        foreach (var pair in _orderId2RequestId.ToArray())
        {
            if (now - pair.Value.CreatedAt <= OrderMappingTtl)
            {
                continue;
            }

            if (_orderId2RequestId.TryRemove(pair.Key, out var mapping))
            {
                _requestId2StrategyId.TryRemove(mapping.RequestId, out _);
            }
        }

        foreach (var pair in _requestId2StrategyId.ToArray())
        {
            if (now - pair.Value.CreatedAt > OrderMappingTtl)
            {
                _requestId2StrategyId.TryRemove(pair.Key, out _);
            }
        }
    }

    private async Task PostOrder(PostOrderRequest request, CancellationToken cancellationToken)
    {
        var requestId = request.RequestId;
        var strategyId = request.StrategyId;
        var sequentialId = request.SignalSequentialId;

        _requestId2StrategyId[request.RequestId] = new StrategyMapping(strategyId, sequentialId, DateTimeOffset.UtcNow);

        var result = await _executionEngine.PostOrderAsync(request, cancellationToken);

        if (result.Outcome == PostOrderOutcome.DefinitelyFailed)
        {
            _requestId2StrategyId.TryRemove(requestId, out _);
            return;
        }

        if (result.Outcome == PostOrderOutcome.Succeeded)
        {
            _orderId2RequestId[result.OrderId!] = new OrderMapping(requestId, DateTimeOffset.UtcNow);
        }
    }

    private readonly record struct OrderMapping(Guid RequestId, DateTimeOffset CreatedAt);
    private readonly record struct StrategyMapping(Guid StrategyId, long SignalSequentialId, DateTimeOffset CreatedAt);
}
