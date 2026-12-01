using System.Threading.Channels;
using Market.Core;
using Market.Core.Models;
using Market.Core.OrderProcessing;
using Market.Core.Repositories;
using Microsoft.Extensions.Options;


namespace Market.Gateways.Tinvest.BackgroundServices;

public class RiskEngineService : BackgroundService
{
    private readonly ChannelReader<PairTradingSignal> _signalsReader;
    private readonly ChannelWriter<PostOrderRequest> _requestsWriter;
    private readonly TinvestSettings _tinvestSettings;

    private readonly RiskEngine _riskEngine;

    private readonly IHostApplicationLifetime _lifetime;
    private readonly ILogger _logger;

    public RiskEngineService(
        Channel<PairTradingSignal> signalsChannel,
        Channel<PostOrderRequest> requestsChannel,
        IOptions<TinvestSettings> tinvestOptions,
        IPortfolioRepository portfolioRepository,
        IStaticDataProvider staticDataProvider,
        IHostApplicationLifetime lifetime,
        ILoggerFactory loggerFactory)
    {
        _tinvestSettings = tinvestOptions.Value;
        _signalsReader = signalsChannel.Reader;
        _requestsWriter = requestsChannel.Writer;
        _lifetime = lifetime;
        _logger = loggerFactory.CreateLogger<OrderExecutionEngineService>();
        _riskEngine = new RiskEngine(portfolioRepository, staticDataProvider, loggerFactory, _tinvestSettings.FeeRate);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var signal in _signalsReader.ReadAllAsync(stoppingToken))
            {
                if (!IsSignalFresh(signal))
                {
                    _logger.LogWarning(
                        "Stale trading signal skipped. StrategyId={StrategyId} BookTimestamp={BookTimestamp}",
                        signal.StrategyId,
                        signal.Timestamp);
                    continue;
                }

                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    _logger.LogDebug("Trading signal received: {Signal}", signal);
                }

                foreach (var request in _riskEngine.HandleTradingSignal(signal))
                {
                    _requestsWriter.TryWrite(request);
                }
            }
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


    private bool IsSignalFresh(PairTradingSignal signal)
    {
        var maxAge = _tinvestSettings.SignalMaxAge;

        if (maxAge <= TimeSpan.Zero || signal.Timestamp == default)
        {
            return true;
        }

        return DateTimeOffset.UtcNow - ToUtc(signal.Timestamp) <= maxAge;
    }

    private static DateTimeOffset ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => new DateTimeOffset(value),
        DateTimeKind.Local => new DateTimeOffset(value.ToUniversalTime()),
        _ => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)),
    };

}
