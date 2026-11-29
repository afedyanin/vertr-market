using Market.Core.Algos;
using Market.Core.FileStore;
using Market.Core.Models;
using Market.Infrastructure;
using Market.Infrastructure.Repositories;

namespace Market.Backtest.Tests;

public class BacktestSampleTests
{
    [TestCase("Data\\Books\\books_2026-11-27.bin.gz", "Data\\Strategies\\basic_01.json", "Data\\StaticData")]
    public async Task CanRunSimpleBacktest(string booksFilePath, string strategyFilePath, string staticDataPath)
    {
        var books = OrderBookFileReader.ReadAsync(booksFilePath);
        var algoMetadata = AlgoMetadataLoader.Load(strategyFilePath);

        var provider = new JsonStaticDataProvider();
        await provider.LoadFrom(staticDataPath);

        var assetX = provider.GetByAssetId(algoMetadata.AssetX);
        Assert.That(assetX, Is.Not.Null);

        var assetY = provider.GetByAssetId(algoMetadata.AssetY);
        Assert.That(assetY, Is.Not.Null);

        var strategy = AlgoFactory.Create(algoMetadata, provider);
        var execution = new BacktestOrderExecution(provider, new BacktestExecutionOptions());
        var portfolio = new Portfolio { StrategyId = strategy.StrategyId };

        var signalCount = 0;
        var tradeCount = 0;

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

            signalCount++;
            // Console.WriteLine($"# {signalsCount} Time={book.Timestamp:O} XQty={signal.XQtyLots} YQty={signal.YQtyLots}");

            var trades = execution.Execute(signal);

            if (trades == null || trades.Length == 0)
            {
                continue;
            }

            foreach (var trade in trades)
            {
                tradeCount++;
                portfolio.Update(trade);
            }

            strategy.ReconcilePosition(
                portfolio.Get(assetX.Id)?.Quantity ?? 0m,
                portfolio.Get(assetY.Id)?.Quantity ?? 0m);
        }

        // TODO: Close all positions if req

        Console.WriteLine($"Cash={portfolio.Positions.Sum(p => p.Cash)} Comission={portfolio.Commission:N} Signals={signalCount} Trades={tradeCount}");

        foreach (var pos in portfolio.Positions)
        {
            Console.WriteLine($"## AssetId={pos.AssetId} Qty={pos.Quantity} Price={pos.Price} Cach={pos.Cash} Comission={pos.Commission} State={pos.State}");
        }

        Assert.Pass();
    }
}
