using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Market.Core.OrderProcessing;

public class OrderRequestHandler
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

    public Guid? GetStrategyId(string orderId)
    {
        if (!_orderId2RequestId.TryGetValue(orderId, out var mapping))
        {
            return null;
        }

        if (!_requestId2StrategyId.TryGetValue(mapping.RequestId, out var strategy))
        {
            return null;
        }

        return strategy.StrategyId;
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

        _requestId2StrategyId[request.RequestId] = new StrategyMapping(strategyId, DateTimeOffset.UtcNow);

        var result = await _executionEngine.PostOrderAsync(request, cancellationToken);

        if (result.Outcome == PostOrderOutcome.DefinitelyFailed)
        {
            _requestId2StrategyId.TryRemove(requestId, out _);
            return;
        }

        if (result.Outcome == PostOrderOutcome.Succeeded)
        {
            _orderId2RequestId[result.OrderId!] = new OrderMapping(requestId, DateTimeOffset.UtcNow, result.ExecutedComission);
        }
    }

    private sealed class OrderMapping(Guid requestId, DateTimeOffset createdAt, decimal commission)
    {
        public Guid RequestId { get; } = requestId;

        public DateTimeOffset CreatedAt { get; } = createdAt;

        public decimal Commission { get; } = commission;
    }

    private readonly record struct StrategyMapping(Guid StrategyId, DateTimeOffset CreatedAt);
}
