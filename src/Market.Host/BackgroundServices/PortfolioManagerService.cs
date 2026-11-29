using System.Threading.Channels;
using Market.Core.Models;
using Market.Core.Repositories;

namespace Market.Host.BackgroundServices;

public class PortfolioManagerService : BackgroundService
{
    private readonly IPortfolioRepository _portfolioRepository;
    private readonly IStrategyRegistry _strategies;

    private readonly ChannelReader<MyTrade> _tradesChannelReader;
    private readonly ILogger<PortfolioManagerService> _logger;

    public PortfolioManagerService(
        IPortfolioRepository portfolioRepository,
        IStrategyRegistry strategies,
        Channel<MyTrade> tradesChannel,
        ILoggerFactory loggerFactory)
    {
        _portfolioRepository = portfolioRepository;
        _strategies = strategies;
        _tradesChannelReader = tradesChannel.Reader;
        _logger = loggerFactory.CreateLogger<PortfolioManagerService>();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation($"PositionManagerService started.");

        try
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

                        // The actual position is more important than the strategy's intentions:
                        // after each executed trade, reconcile its state.
                        _strategies.TryGet(strategyId, out var strategy);

                        if (strategy != null)
                        {
                            var xQty = portfolio.Get(strategy.AssetX.Id)?.Quantity ?? 0m;
                            var yQty = portfolio.Get(strategy.AssetY.Id)?.Quantity ?? 0m;

                            // TODO: Fix partial update
                            strategy.ReconcilePosition(xQty, yQty);
                        }
                    }

                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Trade processing failed for StrategyId={StrategyId}. Skipping trade TradeId={TradeId}.", trade.StrategyId, trade.TradeId);
                    }
                }
            }
        }
        catch (OperationCanceledException)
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
}
