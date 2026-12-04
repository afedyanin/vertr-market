using Market.Backtest.Tests.Harness;
using Market.Core.Models;

namespace Market.Backtest.Tests;

[TestFixture(Explicit = true)]
public class BacktestRunTests
{
    [TestCase("Data\\Books\\books_2026-11-27.bin.gz", "Data\\Strategies\\basic_01.json", "Data\\StaticData")]
    [TestCase("Data\\Books\\books_2026-12-02.bin.gz", "Data\\Strategies\\basic_01.json", "Data\\StaticData")]
    public async Task CanRunSimpleBacktest(string booksFilePath, string strategyFilePath, string staticDataPath)
    {
        var from = new DateTime(2026, 12, 2, 6, 0, 0, DateTimeKind.Utc); // 9:00 MSK
        var to = from.AddHours(110); // 20:00 MSK
        var backtestOptions = new BacktestExecutionOptions
        {
            CommissionPercent = 0.0,
            MaxLevelParticipation = 1.0,
            MaxTradeQty = 0, // do not split
            SlippagePercent = 0.0,
            From = from,
            To = to,
        };

        var bt = new BacktestRun(backtestOptions);
        var result = await bt.RunBacktest(booksFilePath, strategyFilePath, staticDataPath);

        Console.WriteLine($"Strategy: {result.Algo}");
        Console.WriteLine("================================");
        DumpPortfolio(result.Portfolio);
        Console.WriteLine("================================");
        DumpSignals(result);
        Assert.Pass();
    }

    private static void DumpSignals(BacktestResult btr, bool detailed = false)
    {
        foreach (var signal in btr.Signals)
        {
            if (signal.SignalType == PairTradingSignalType.Nop)
            {
                continue;
            }

            Console.WriteLine(signal);

            var found = btr.PostOrderRequests.Where(r => r.SignalSequentialId == signal.SequentialId);
            if (found.Any())
            {
                if (detailed)
                {
                    foreach (var request in found)
                    {
                        Console.WriteLine($"\tORD => {request}");
                    }

                    foreach (var trade in btr.Portfolio.Trades.Where(t => t.SignalSequentialId == signal.SequentialId))
                    {
                        Console.WriteLine($"\tTR ==> {trade}");
                    }
                }

                var snapshot = btr.PositionsHistory.SingleOrDefault(p => p.TradingSignalId == signal.SequentialId);

                if (snapshot is not null)
                {
                    foreach (var pos in snapshot.Positions)
                    {
                        Console.WriteLine($"\tPOS ===> {pos}");
                    }
                }
            }
        }
    }

    private static void DumpPortfolio(Portfolio portfolio)
    {
        Console.WriteLine($"Cash={portfolio.Positions.Sum(p => p.Cash)} Comission={portfolio.Commission:N}");

        foreach (var pos in portfolio.Positions)
        {
            Console.WriteLine($"## {pos}");
        }

        Console.WriteLine("--------------------------------");

        foreach (var commission in portfolio.Commissions.GroupBy(c => c.AssetId))
        {
            Console.WriteLine($"Commisions: AssetId={commission.Key} Value={commission.Sum(c => c.Value)} ");
        }

        Console.WriteLine("--------------------------------");

        foreach (var trade in portfolio.Trades.GroupBy(c => c.AssetId))
        {
            Console.WriteLine($"Trades by AssetId={trade.Key} Value={trade.Sum(t => t.Qty * t.Price)}");
        }

        Console.WriteLine("--------------------------------");
        Console.WriteLine($"Trades count={portfolio.Trades.Length} Commisions count={portfolio.Commissions.Length}");
    }
}
