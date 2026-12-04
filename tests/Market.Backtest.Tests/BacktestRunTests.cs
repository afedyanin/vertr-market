using Market.Backtest.Tests.Harness;
using Market.Core.Models;

namespace Market.Backtest.Tests;

[TestFixture]
public class BacktestRunTests
{
    [TestCase("Data\\Books\\books_2026-11-27.bin.gz", "Data\\Strategies\\basic_01.json", "Data\\StaticData")]
    public async Task CanRunSimpleBacktest(string booksFilePath, string strategyFilePath, string staticDataPath)
    {
        var backtestOptions = new BacktestExecutionOptions
        {
            CommissionPercent = 0.0,
            MaxLevelParticipation = 1.0,
            MaxTradeQty = 0, // do not split
            SlippagePercent = 0.0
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

    private static void DumpSelectedSignals(long[] signalIds, IEnumerable<PairTradingSignal> signals)
    {
        var selected = signals.Where(t => signalIds.Contains(t.SequentialId));

        foreach (var signal in selected.OrderBy(s => s.SequentialId))
        {
            Console.WriteLine(signal);
        }
    }

    private static void DumpSignals(BacktestResult btr)
    {
        foreach (var signal in btr.Signals)
        {
            if (signal.SignalType == PairTradingSignalType.Nop)
            {
                continue;
            }

            var found = btr.PostOrderRequests.Where(r => r.SignalSequentialId == signal.SequentialId);
            if (found.Any())
            {
                Console.WriteLine(signal);
                foreach (var request in found)
                {
                    //Console.WriteLine($"\tORD => {request}");
                }

                foreach (var trade in btr.Portfolio.Trades.Where(t => t.SignalSequentialId == signal.SequentialId))
                {
                    //Console.WriteLine($"\t\tTR ==> {trade}");
                }

                var snapshot = btr.PositionsHistory.SingleOrDefault(p => p.TradingSignalId == signal.SequentialId);

                if (snapshot is not null)
                {
                    foreach (var pos in snapshot.Positions)
                    {
                        Console.WriteLine($"\t\t\tPOS ===> {pos}");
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
