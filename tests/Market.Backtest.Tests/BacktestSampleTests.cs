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

        DumpPortfolio(result.Portfolio);
        Console.WriteLine("================================");
        DumpSignals(result.Signals, result.PostOrderRequests);
        Console.WriteLine("================================");

        Assert.Pass();
    }

    private static void DumpSignals(IEnumerable<PairTradingSignal> signals, IEnumerable<PostOrderRequest> requests)
    {
        var lastSignalType = PairTradingSignalType.Nop;

        foreach (var signal in signals)
        {
            if (signal.SignalType == PairTradingSignalType.Nop)
            {
                continue;
            }

            if (signal.SignalType != lastSignalType)
            {
                Console.WriteLine($"# {signal}");
                lastSignalType = signal.SignalType;
                DumpRequests(requests, signal.SequentialId);
            }
        }
    }

    private static void DumpRequests(IEnumerable<PostOrderRequest> requests, long sequentialId)
    {
        var found = requests.Where(r => r.SignalSequentialId == sequentialId);

        if (found.Any())
        {
            foreach (var request in found)
            {
                Console.WriteLine($"===> {request}");
            }
        }
        else
        {
            Console.WriteLine("===> skipping");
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

            var count = 0;
            foreach (var entry in trade.OrderBy(t => t.Timestamp))
            {
                Console.WriteLine($"##{count++} {entry}");
            }
        }

        Console.WriteLine("--------------------------------");
        Console.WriteLine($"Tratdes count={portfolio.Trades.Length} Commisions count={portfolio.Commissions.Length}");
    }
}
