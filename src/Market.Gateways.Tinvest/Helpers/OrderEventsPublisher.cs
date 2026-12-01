using System.Collections.Concurrent;
using System.Text.Json;
using Market.Core.OrderProcessing;
using StackExchange.Redis;

namespace Market.Gateways.Tinvest.Helpers;

public class OrderEventsPublisher
{
    private readonly IDatabase _redisDb;
    private readonly ConcurrentDictionary<ushort, RedisChannel> _requestsChannelCache = new();
    private readonly ConcurrentDictionary<ushort, RedisChannel> _responsesChannelCache = new();
    private readonly ConcurrentDictionary<ushort, RedisChannel> _errorsChannelCache = new();

    private readonly ILogger _logger;

    public OrderEventsPublisher(
        IConnectionMultiplexer redis,
        ILoggerFactory loggerFactory)
    {
        _redisDb = redis.GetDatabase();
        _logger = loggerFactory.CreateLogger<OrderEventsPublisher>();
    }

    public async Task PublishRequestAsync(ushort assetId, Tinkoff.InvestApi.V1.PostOrderRequest postRequest)
    {
        try
        {
            var channel = _requestsChannelCache.GetOrAdd(
                assetId,
                static id => new RedisChannel($"orders:requests:{id}", RedisChannel.PatternMode.Auto));

            await _redisDb.PublishAsync(channel, JsonSerializer.Serialize(postRequest), CommandFlags.FireAndForget);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cannot publish order request to Redis. OrderId={OrderId}", postRequest.OrderId);
        }
    }

    public async Task PublishResponseAsync(ushort assetId, Tinkoff.InvestApi.V1.PostOrderResponse response)
    {
        try
        {
            var channel = _responsesChannelCache.GetOrAdd(
                assetId,
                static id => new RedisChannel($"orders:responses:{id}", RedisChannel.PatternMode.Auto));

            await _redisDb.PublishAsync(channel, JsonSerializer.Serialize(response), CommandFlags.FireAndForget);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cannot publish order response to Redis. OrderId={OrderId}", response.OrderRequestId);
        }
    }

    public async Task PublishErrorAsync(OrderErrorEvent orderErrorEvent)
    {
        try
        {
            var channel = _errorsChannelCache.GetOrAdd(
                orderErrorEvent.AssetId,
                static id => new RedisChannel($"orders:errors:{id}", RedisChannel.PatternMode.Auto));

            var payload = JsonSerializer.Serialize(orderErrorEvent);

            await _redisDb.PublishAsync(
                channel,
                payload,
                CommandFlags.FireAndForget).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cannot publish order error to Redis. OrderId={OrderId}", orderErrorEvent.OrderRequestId);
        }
    }
}
