using Market.Core;
using Market.Core.Algos;
using Market.Core.Models;
using Market.Core.OrderProcessing;
using Market.Core.Repositories;
using Market.Infrastructure.FileStore;
using Market.Infrastructure.Repositories;
using Microsoft.Extensions.Logging.Abstractions;

namespace Market.Backtest.Tests.Harness;

public class BacktestRun
{
    private readonly BacktestExecutionOptions _executionOptions;
    private readonly BacktestOrderExecution _orderExecution;
    private readonly double _feeRate;
    private readonly DateTime? _from;
    private readonly DateTime? _to;

    public BacktestRun(BacktestExecutionOptions executionOptions)
    {
        _executionOptions = executionOptions;
        _orderExecution = new BacktestOrderExecution(executionOptions);
        _feeRate = _executionOptions.CommissionPercent / 100.0;
        _from = _executionOptions.From;
        _to = _executionOptions.To;
    }

    public async Task<BacktestResult> RunBacktest(
        string booksFilePath,
        string strategyFilePath,
        string staticDataPath)
    {
        var books = OrderBookFileReader.ReadAsync(booksFilePath);
        var algoMetadata = AlgoMetadataLoader.Load(strategyFilePath);

        var provider = new JsonStaticDataProvider();
        await provider.LoadFrom(staticDataPath);

        var assetX = provider.GetByAssetId(algoMetadata.AssetX) ??
            throw new InvalidOperationException($"Cannot find asset by Id={algoMetadata.AssetX}");

        var assetY = provider.GetByAssetId(algoMetadata.AssetY) ??
            throw new InvalidOperationException($"Cannot find asset by Id={algoMetadata.AssetY}");

        var strategy = AlgoFactory.Create(algoMetadata);
        var portfolioRepository = new PortfolioRepository();
        var portfolio = portfolioRepository.GetOrCreate(strategy.StrategyId);
        var riskEngine = new RiskEngine(portfolioRepository, provider, NullLoggerFactory.Instance, _feeRate);
        var btResult = new BacktestResult { Algo = algoMetadata, Portfolio = portfolio };

        PairTradingSignal? lastSignal = null;

        await foreach (var book in books)
        {
            var timeStamp = book.Timestamp;

            if (_from.HasValue && timeStamp < _from.Value)
            {
                continue;
            }

            if (_to.HasValue && timeStamp > _to.Value)
            {
                continue;
            }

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
            btResult.Signals.Add(signal);
            var requests = riskEngine.HandleTradingSignal(signal);

            if (!requests.Any())
            {
                continue;
            }

            ExecuteRequests(portfolio, signal, requests, provider);
            btResult.PostOrderRequests.AddRange(requests);
            btResult.PositionsHistory.Add(PortfolioSnapshot.Create(signal.Timestamp, signal.SequentialId, portfolio));
        }

        if (lastSignal is null)
        {
            return btResult;
        }

        var closeSignal = new PairTradingSignal()
        {
            SequentialId = lastSignal.SequentialId + 1,
            BookX = lastSignal.BookX,
            BookY = lastSignal.BookY,
            StrategyId = lastSignal.StrategyId,
            Timestamp = lastSignal.Timestamp,
            SignalType = PairTradingSignalType.Close
        };

        var closeRequests = riskEngine.HandleTradingSignal(closeSignal);

        if (closeRequests.Any())
        {
            btResult.Signals.Add(closeSignal);
            btResult.PostOrderRequests.AddRange(closeRequests);
            ExecuteRequests(portfolio, closeSignal, closeRequests, provider);
        }

        return btResult;
    }

    private void ExecuteRequests(
        Portfolio portfolio,
        PairTradingSignal signal,
        IEnumerable<PostOrderRequest> requests,
        IStaticDataProvider staticDataProvider)
    {
        foreach (var request in requests)
        {
            (var trades, var commission) = _orderExecution.Execute(signal, request, staticDataProvider);

            if (!trades.Any())
            {
                continue;
            }

            foreach (var trade in trades)
            {
                portfolio.Update(trade);
            }

            if (commission.Value != decimal.Zero)
            {
                portfolio.UpdateCommission(commission);
            }
        }
    }
}
