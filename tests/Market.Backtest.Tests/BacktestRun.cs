using Market.Core;
using Market.Core.Algos;
using Market.Core.Models;
using Market.Core.OrderProcessing;
using Market.Infrastructure.FileStore;
using Market.Infrastructure.Repositories;
using Microsoft.Extensions.Logging.Abstractions;

namespace Market.Backtest.Tests;

public class BacktestRun
{
    private readonly BacktestExecutionOptions _executionOptions;
    private readonly BacktestOrderExecution _orderExecution;
    private readonly double _feeRate;

    public BacktestRun(BacktestExecutionOptions executionOptions)
    {
        _executionOptions = executionOptions;
        _orderExecution = new BacktestOrderExecution(executionOptions);
        _feeRate = _executionOptions.CommissionPercent / 100.0;
    }

    public async Task<Portfolio> RunBacktest(
        string booksFilePath,
        string strategyFilePath,
        string staticDataPath)
    {
        var books = OrderBookFileReader.ReadAsync(booksFilePath);
        var algoMetadata = AlgoMetadataLoader.Load(strategyFilePath);

        var provider = new JsonStaticDataProvider();
        await provider.LoadFrom(staticDataPath);

        var assetX = provider.GetByAssetId(algoMetadata.AssetX);
        Assert.That(assetX, Is.Not.Null);

        var assetY = provider.GetByAssetId(algoMetadata.AssetY);
        Assert.That(assetY, Is.Not.Null);

        var strategy = AlgoFactory.Create(algoMetadata);
        var portfolioRepository = new PortfolioRepository();
        var portfolio = portfolioRepository.GetOrCreate(strategy.StrategyId);
        var riskEngine = new RiskEngine(portfolioRepository, provider, NullLoggerFactory.Instance, _feeRate);

        PairTradingSignal? lastSignal = null;

        await foreach (var book in books)
        {
            if (!book.IsValid)
            {
                continue;
            }

            if (book.AssetId != assetX.Id && book.AssetId != assetY.Id)
            {
                continue;
            }

            var signal = strategy.ProcessBook(book);

            if (signal is null)
            {
                continue;
            }

            lastSignal = signal;
            var requests = riskEngine.HandleTradingSignal(signal);
            ExecuteRequests(portfolio, signal, requests);
        }

        if (lastSignal is null)
        {
            return portfolio;
        }

        var closeSignal = new PairTradingSignal()
        {
            BookX = lastSignal.BookX,
            BookY = lastSignal.BookY,
            StrategyId = lastSignal.StrategyId,
            Timestamp = lastSignal.Timestamp,
            SignalType = PairTradingSignalType.Close
        };

        var closeRequests = riskEngine.HandleTradingSignal(closeSignal);
        ExecuteRequests(portfolio, closeSignal, closeRequests);

        return portfolio;
    }

    private void ExecuteRequests(Portfolio portfolio, PairTradingSignal signal, IEnumerable<PostOrderRequest> requests)
    {
        foreach (var request in requests)
        {
            (var trades, var commission) = _orderExecution.Execute(signal, request);

            if (!trades.Any())
            {
                continue;
            }

            foreach (var trade in trades)
            {
                portfolio.Update(trade);
            }

            portfolio.UpdateCommission(commission);
        }
    }
}
