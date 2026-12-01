using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Market.Core.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Market.Infrastructure.BackgroundServices;

public class RedisCommissionsPublisherService : BackgroundService
{
    private readonly ChannelReader<CommissionEntry> _reader;
    private readonly ILogger<RedisCommissionsPublisherService> _logger;
    private readonly IDatabase _redisDb;
    private readonly ConcurrentDictionary<ushort, RedisChannel> _channelCache = new();

    public RedisCommissionsPublisherService(
        IConnectionMultiplexer redis,
        Channel<CommissionEntry> channel,
        ILoggerFactory loggerFactory)
    {
        _reader = channel.Reader;
        _redisDb = redis.GetDatabase();
        _logger = loggerFactory.CreateLogger<RedisCommissionsPublisherService>();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Starting commissions redis publisher...");

        try
        {
            await foreach (var entry in _reader.ReadAllAsync(stoppingToken))
            {
                var redisChannel = _channelCache.GetOrAdd(
                    entry.AssetId,
                    symbol => new RedisChannel($"commissions:{symbol}", RedisChannel.PatternMode.Auto));

                await _redisDb.PublishAsync(
                    redisChannel,
                    JsonSerializer.Serialize(entry, entry.GetType()),
                    CommandFlags.FireAndForget);

                /*
                await _redisDb.PublishAsync(
                    redisChannel,
                    MessagePackSerializer.Serialize(trade, cancellationToken: stoppingToken),
                    CommandFlags.FireAndForget);
                */
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Commissions redis publisher error. Message={Message}", ex.Message);
        }

        _logger.LogInformation("Commissions redis publisher stopped.");
    }
}
