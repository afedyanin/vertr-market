using Market.Backtest.Tests.Harness;
using Market.Core.Models;
using Market.Core.OrderProcessing;

namespace Market.Backtest.Tests;

[TestFixture]
public class BacktestSampleTests
{
    [TestCase("Data\\Books\\books_2026-11-27.bin.gz", "Data\\Strategies\\basic_01.json", "Data\\StaticData")]
    public async Task CanRunSimpleBacktest(string booksFilePath, string strategyFilePath, string staticDataPath)
    {
        var backtestOptions = new BacktestExecutionOptions
        {
            CommissionPercent = 0.05,
            MaxLevelParticipation = 0.9,
            MaxTradeLots = 10,
            SlippagePercent = 10
        };

        var bt = new BacktestRun(backtestOptions);
        var result = await bt.RunBacktest(booksFilePath, strategyFilePath, staticDataPath);

        Console.WriteLine($"Strategy: {result.Algo}");
        Console.WriteLine("================================");
        DumpPortfolio(result.Portfolio);
        Console.WriteLine("================================");
        DumpSignals(result.Signals, result.PostOrderRequests, result.Portfolio.Trades);
        Console.WriteLine("================================");

        Assert.Pass();
    }

    private static void DumpSignals(
        IEnumerable<PairTradingSignal> signals,
        IEnumerable<PostOrderRequest> requests,
        IEnumerable<MyTrade> trades)
    {
        foreach (var signal in signals)
        {
            if (signal.SignalType == PairTradingSignalType.Nop)
            {
                continue;
            }

            var found = requests.Where(r => r.SignalSequentialId == signal.SequentialId);
            if (found.Any())
            {
                Console.WriteLine(signal);
                foreach (var request in found)
                {
                    Console.WriteLine($"\tORD => {request}");
                }

                foreach (var trade in trades.Where(t => t.SignalSequentialId == signal.SequentialId))
                {
                    Console.WriteLine($"\tTR ==> {trade}");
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
