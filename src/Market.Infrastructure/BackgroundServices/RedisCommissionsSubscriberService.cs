using System.Text.Json;
using System.Threading.Channels;
using Market.Core.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Market.Infrastructure.BackgroundServices;

public class RedisCommissionsSubscriberService : BackgroundService
{
    private readonly ISubscriber _subscriber;
    private readonly ChannelWriter<CommissionEntry> _writer;
    private readonly ILogger<RedisCommissionsSubscriberService> _logger;

    public RedisCommissionsSubscriberService(
        IConnectionMultiplexer redis,
        Channel<CommissionEntry> channel,
        ILoggerFactory loggerFactory)
    {
        _subscriber = redis.GetSubscriber();
        _writer = channel.Writer;
        _logger = loggerFactory.CreateLogger<RedisCommissionsSubscriberService>();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var patternChannel = new RedisChannel("commissions:*", RedisChannel.PatternMode.Pattern);

        _logger.LogInformation($"Subscribing to channel pattern: {patternChannel}");

        await _subscriber.SubscribeAsync(patternChannel, (channel, value) =>
        {
            try
            {
                if (value.IsNullOrEmpty)
                {
                    return;
                }

                //var trade = MessagePackSerializer.Deserialize<MyTrade>(value, cancellationToken: stoppingToken);
                var entry = JsonSerializer.Deserialize<CommissionEntry>((string)value!);
                _writer.TryWrite(entry!);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Redis commissions subscriber error. Message={Message}", ex.Message);
            }
        });

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Unsubscribing from commissions redis channel...");
            await _subscriber.UnsubscribeAsync(patternChannel);
        }
    }
}

