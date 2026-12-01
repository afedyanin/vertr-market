using System.Threading.Channels;
using Market.Core.Models;
using Market.Core.Repositories;

namespace Market.Host.BackgroundServices;

public class PortfolioManagerService : BackgroundService
{
    private readonly IPortfolioRepository _portfolioRepository;
    private readonly ChannelReader<MyTrade> _tradesChannelReader;
    private readonly ChannelReader<CommissionEntry> _commissionsChannelReader;
    private readonly ILogger<PortfolioManagerService> _logger;

    public PortfolioManagerService(
        IPortfolioRepository portfolioRepository,
        Channel<MyTrade> tradesChannel,
        Channel<CommissionEntry> commissionsChannel,
        ILoggerFactory loggerFactory)
    {
        _portfolioRepository = portfolioRepository;
        _tradesChannelReader = tradesChannel.Reader;
        _commissionsChannelReader = commissionsChannel.Reader;
        _logger = loggerFactory.CreateLogger<PortfolioManagerService>();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation($"PositionManagerService started.");

        try
        {
            var tradesTask = HandleTrades(stoppingToken);
            var commissionsTask = HandleCommissions(stoppingToken);
            await Task.WhenAll(tradesTask, commissionsTask);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation("PositionManagerService cancelled.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "PositionManagerService error. Message={Mesage}", ex.Message);
        }
        finally
        {
            _logger.LogInformation("PositionManagerService stopped.");
        }
    }

    private async Task HandleTrades(CancellationToken stoppingToken)
    {
        while (await _tradesChannelReader.WaitToReadAsync(stoppingToken))
        {
            while (_tradesChannelReader.TryRead(out var trade))
            {
                try
                {
                    var strategyId = trade.StrategyId ?? Guid.Empty;
                    var portfolio = _portfolioRepository.GetOrCreate(strategyId);
                    portfolio.Update(trade);
                }

                catch (Exception ex)
                {
                    _logger.LogError(ex, "Trade processing failed for StrategyId={StrategyId}. Skipping trade TradeId={TradeId}.", trade.StrategyId, trade.TradeId);
                }
            }
        }
    }
    private async Task HandleCommissions(CancellationToken stoppingToken)
    {
        while (await _commissionsChannelReader.WaitToReadAsync(stoppingToken))
        {
            while (_commissionsChannelReader.TryRead(out var entry))
            {
                try
                {
                    var strategyId = entry.StrategyId;
                    var portfolio = _portfolioRepository.GetOrCreate(strategyId);
                    portfolio.UpdateCommission(entry);
                }

                catch (Exception ex)
                {
                    _logger.LogError(ex, "Commission processing failed for StrategyId={StrategyId}. Skipping commission entry.", entry.StrategyId);
                }
            }
        }
    }
}
