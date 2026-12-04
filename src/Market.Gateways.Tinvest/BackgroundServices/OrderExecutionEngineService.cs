using System.Collections.Concurrent;
using System.Threading.Channels;
using Grpc.Core;
using Market.Core.Models;
using Market.Core.OrderProcessing;
using Market.Core.Repositories;
using Market.Gateways.Tinvest.Helpers;
using Market.Gateways.Tinvest.OrderProcessing;
using Market.Gateways.Tinvest.TradeProcessing;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using Tinkoff.InvestApi;
using Tinkoff.InvestApi.V1;

namespace Market.Gateways.Tinvest.BackgroundServices;

public sealed class OrderExecutionEngineService : BackgroundService, IOrderExecutionEngine
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    private readonly ChannelReader<Core.OrderProcessing.PostOrderRequest> _requestsReader;
    private readonly ChannelReader<OrderTrades> _orderTradesReader;
    private readonly ChannelWriter<MyTrade> _myTradesWriter;
    private readonly ChannelWriter<CommissionEntry> _commissionsWriter;
    private readonly IStaticDataProvider _staticDataProvider;
    private readonly TinvestSettings _tinvestSettings;
    private readonly InvestApiClient _apiClient;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly ILogger _logger;
    private readonly OrderRequestHandler _orderRequestHandler;
    private readonly TradesHandler _tradesHandler;
    private readonly OrderEventsPublisher _orderEventsPublisher;
    private readonly ConcurrentDictionary<Guid, StrategyRequestQueue> _strategyQueues = new();

    public OrderExecutionEngineService(
        IConnectionMultiplexer redis,
        Channel<Core.OrderProcessing.PostOrderRequest> requestsChannel,
        Channel<OrderTrades> orderTradesChannel,
        Channel<MyTrade> tradesChannel,
        Channel<CommissionEntry> commissionsChannel,
        IOptions<TinvestSettings> tinvestOptions,
        InvestApiClient apiClient,
        IStaticDataProvider staticDataProvider,
        IHostApplicationLifetime lifetime,
        ILoggerFactory loggerFactory)
    {
        _requestsReader = requestsChannel.Reader;
        _orderTradesReader = orderTradesChannel.Reader;
        _myTradesWriter = tradesChannel.Writer;
        _commissionsWriter = commissionsChannel.Writer;
        _tinvestSettings = tinvestOptions.Value;
        _apiClient = apiClient;
        _staticDataProvider = staticDataProvider;
        _lifetime = lifetime;
        _logger = loggerFactory.CreateLogger<OrderExecutionEngineService>();

        _orderRequestHandler = new OrderRequestHandler(this, loggerFactory);
        _orderEventsPublisher = new OrderEventsPublisher(redis, loggerFactory);
        _tradesHandler = new TradesHandler(this);
    }

    public (Guid? strategyId, long? signalId) GetCorrelationData(string orderId) => _orderRequestHandler.GetCorrelationData(orderId);

    public async Task<Core.OrderProcessing.PostOrderResponse> PostOrderAsync(Core.OrderProcessing.PostOrderRequest postRequest, CancellationToken cancellationToken)
    {
        var requestId = postRequest.RequestId;
        var assetId = postRequest.Asset.Id;
        var strategyId = postRequest.StrategyId;
        var tinvestOrderRequest = PostOrderFactory.CreatePostOrder(_tinvestSettings.AccountId, postRequest);
        await _orderEventsPublisher.PublishRequestAsync(assetId, tinvestOrderRequest);

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            if (_tinvestSettings.OrderRequestTimeout > TimeSpan.Zero)
            {
                timeoutCts.CancelAfter(_tinvestSettings.OrderRequestTimeout);
            }

            var tinvestResponse = await _apiClient.Orders.PostOrderAsync(tinvestOrderRequest, cancellationToken: timeoutCts.Token);
            await _orderEventsPublisher.PublishResponseAsync(assetId, tinvestResponse);

            var definitelyFailed = tinvestResponse.ExecutionReportStatus == OrderExecutionReportStatus.ExecutionReportStatusRejected
                || (tinvestResponse.ExecutionReportStatus == OrderExecutionReportStatus.ExecutionReportStatusCancelled
                    && tinvestResponse.LotsExecuted == 0);

            if (definitelyFailed)
            {
                _logger.LogError(
                    "Order rejected or cancelled without execution. OrderId={OrderId} Status={Status} Reason={Reason}",
                    requestId,
                    tinvestResponse.ExecutionReportStatus,
                    tinvestResponse.Message);

                var errorEvent = new OrderErrorEvent(strategyId, requestId, assetId, tinvestResponse.Message, DateTimeOffset.UtcNow);
                await _orderEventsPublisher.PublishErrorAsync(errorEvent);

                return new Core.OrderProcessing.PostOrderResponse
                {
                    Outcome = PostOrderOutcome.DefinitelyFailed,
                    Request = postRequest
                };
            }

            var orderId = tinvestResponse.OrderId;
            _tradesHandler.PublishPendingTrades(orderId, strategyId, postRequest.SignalSequentialId);
            PublishCommission(strategyId, assetId, tinvestResponse.ExecutedCommission);

            return new Core.OrderProcessing.PostOrderResponse
            {
                Outcome = PostOrderOutcome.Succeeded,
                Request = postRequest,
                OrderId = orderId,
                LotsExecuted = tinvestResponse.LotsExecuted,
                ExecutedCommission = tinvestResponse.ExecutedCommission
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError("Order request timed out; execution state is unknown. RequestId={RequestId}", requestId);

            var errorEvent = new OrderErrorEvent(strategyId, requestId, assetId, "Timeout", DateTimeOffset.UtcNow);
            await _orderEventsPublisher.PublishErrorAsync(errorEvent);

            return new Core.OrderProcessing.PostOrderResponse
            {
                Outcome = PostOrderOutcome.Unknown,
                Request = postRequest
            };
        }
        catch (RpcException ex) when (IsDefiniteFailure(ex.StatusCode))
        {
            _logger.LogError(
                "Order rejected by API. OrderId={OrderId} StatusCode={StatusCode} Reason={Reason}",
                requestId,
                ex.StatusCode,
                ex.Status.Detail);

            var errorEvent = new OrderErrorEvent(strategyId, requestId, assetId, ex.Status.Detail, DateTimeOffset.UtcNow);
            await _orderEventsPublisher.PublishErrorAsync(errorEvent);

            return new Core.OrderProcessing.PostOrderResponse
            {
                Outcome = PostOrderOutcome.DefinitelyFailed,
                Request = postRequest
            };

        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Order request failed with unknown state. RequestId={RequestId}", requestId);

            var errorEvent = new OrderErrorEvent(strategyId, requestId, assetId, ex.Message, DateTimeOffset.UtcNow);
            await _orderEventsPublisher.PublishErrorAsync(errorEvent);

            return new Core.OrderProcessing.PostOrderResponse
            {
                Outcome = PostOrderOutcome.DefinitelyFailed,
                Request = postRequest
            };
        }
    }

    public void PublishTrades(IEnumerable<MyTrade> trades)
    {
        foreach (var trade in trades)
        {
            if (!_myTradesWriter.TryWrite(trade))
            {
                _logger.LogError("Cannot publish executed trade; channel is closed. OrderId={OrderId} TradeId={TradeId} StrategyId={StrategyId}",
                    trade.OrderId, trade.TradeId, trade.StrategyId);
            }
        }
    }

    private void PublishCommission(Guid strategyId, ushort assetId, decimal commission)
    {
        var entry = new CommissionEntry
        {
            AssetId = assetId,
            StrategyId = strategyId,
            Value = commission
        };

        if (!_commissionsWriter.TryWrite(entry))
        {
            _logger.LogError("Cannot publish order commision; channel is closed. StrategyId={StrategyId}", strategyId);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var requestsTask = HandleOrderRequests(stoppingToken);
            var orderTradesTask = HandleOrderTrades(stoppingToken);
            var sweepTask = SweepExpiredState(stoppingToken);

            await Task.WhenAll(requestsTask, orderTradesTask, sweepTask);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            // A silently stopped engine is more dangerous than a process crash: signals
            // would keep arriving, but no one would execute them.
            _logger.LogCritical(ex, "Order execution engine failed. Stopping application.");
            _lifetime.StopApplication();
        }
    }

    private async Task HandleOrderRequests(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var request in _requestsReader.ReadAllAsync(cancellationToken))
            {
                _logger.LogDebug("Order request received: {Request}", request);
                Enqueue(request, cancellationToken);
            }
        }
        finally
        {
            // Wait for every strategy queue to finish its remaining requests.
            await Task.WhenAll(_strategyQueues.Values.Select(queue => queue.CompleteAsync()));
        }
    }

    private void Enqueue(Core.OrderProcessing.PostOrderRequest request, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var queue = _strategyQueues.GetOrAdd(
                request.StrategyId,
                _ => new StrategyRequestQueue(
                    request.StrategyId,
                    _orderRequestHandler.HandleOrderRequest,
                    _logger,
                    RemoveQueue,
                    cancellationToken));

            if (queue.TryEnqueue(request))
            {
                return;
            }

            // The queue has drained between GetOrAdd and TryEnqueue; remove it and retry
            // with a new queue so that the request is not lost.
            RemoveQueue(queue);
        }
    }

    private void RemoveQueue(StrategyRequestQueue queue)
    {
        ((ICollection<KeyValuePair<Guid, StrategyRequestQueue>>)_strategyQueues)
            .Remove(new KeyValuePair<Guid, StrategyRequestQueue>(queue.StrategyId, queue));
    }

    private async Task HandleOrderTrades(CancellationToken cancellationToken)
    {
        await foreach (var orderTrades in _orderTradesReader.ReadAllAsync(cancellationToken))
        {
            try
            {
                var asset = _staticDataProvider.GetByExternalId(orderTrades.InstrumentUid);
                var orderId = orderTrades.OrderId;

                if (asset is null)
                {
                    _logger.LogWarning("Trades with unknown asset received. InstrumentUid={InstrumentUid} OrderId={OrderId}",
                        orderTrades.InstrumentUid,
                        orderId);
                    continue;
                }

                (var strategyId, var signalId) = GetCorrelationData(orderId);
                var trades = TinvestMapper.ToMyTrades(orderTrades, asset.Id, strategyId, signalId).ToArray();

                if (trades.Length == 0)
                {
                    continue;
                }

                _tradesHandler.HandleTrades(orderId, strategyId, trades);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error handling order trades. OrderId={OrderId}", orderTrades.OrderId);
            }
        }
    }

    private async Task SweepExpiredState(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(SweepInterval);

        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            var dropped = _tradesHandler.PurgeExpiredTrades();

            if (dropped > 0)
            {
                _logger.LogWarning(
                    "Dropped {TradesCount} pending trades for orders without strategy mapping.",
                    dropped);
            }

            _orderRequestHandler.SweepExpiredState();
        }
    }

    private static bool IsDefiniteFailure(StatusCode statusCode) => statusCode is
        StatusCode.InvalidArgument or
        StatusCode.FailedPrecondition or
        StatusCode.PermissionDenied or
        StatusCode.Unauthenticated or
        StatusCode.NotFound or
        StatusCode.ResourceExhausted or
        StatusCode.OutOfRange or
        StatusCode.Unimplemented;
}
