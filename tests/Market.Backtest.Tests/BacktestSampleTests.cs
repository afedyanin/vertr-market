using Market.Core.Algos;
using Market.Core.FileStore;
using Market.Core.Models;
using Market.Infrastructure;

namespace Market.Backtest.Tests;

public class BacktestSampleTests
{
    [TestCase("Books\\books_2026-11-27.bin.gz", "Strategies\\basic_01.json")]
    public async Task CanRunSimpleBacktest(string booksFilePath, string strategyFilePath)
    {
        var books = OrderBookFileReader.ReadAsync(booksFilePath);
        var algoMetadata = AlgoMetadataLoader.Load(strategyFilePath);
        var strategy = AlgoFactory.Create(algoMetadata);

        var options = new BacktestExecutionOptions
        {
            LotSizeX = (int)algoMetadata.AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.LotSizeX, 1.0),
            LotSizeY = (int)algoMetadata.AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.LotSizeY, 1.0),
        };
        var execution = new BacktestOrderExecution(options);
        var portfolio = new Portfolio { StrategyId = strategy.StrategyId };

        var signalCount = 0;
        var tradeCount = 0;

        await foreach (var book in books)
        {
            if (!book.IsValid)
            {
                continue;
            }

            if (book.AssetId != strategy.AssetX && book.AssetId != strategy.AssetY)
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

            if (strategy is IPositionReconcilable reconcilable)
            {
                // TODO: Check that trades not in lots!
                reconcilable.ReconcilePosition(
                    portfolio.Get(strategy.AssetX)?.Quantity ?? 0m,
                    portfolio.Get(strategy.AssetY)?.Quantity ?? 0m);
            }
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
