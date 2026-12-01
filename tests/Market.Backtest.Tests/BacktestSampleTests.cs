using Market.Core.Models;

namespace Market.Backtest.Tests;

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
        var portfolio = await bt.RunBacktest(booksFilePath, strategyFilePath, staticDataPath);

        DumpPortfolio(portfolio);
        Assert.Pass();
    }

    private static void DumpPortfolio(Portfolio portfolio)
    {
        Console.WriteLine($"Cash={portfolio.Positions.Sum(p => p.Cash)} Comission={portfolio.Commission:N}");

        foreach (var pos in portfolio.Positions)
        {
            Console.WriteLine($"## AssetId={pos.AssetId} Qty={pos.Quantity} Price={pos.Price} Cach={pos.Cash} Comission={pos.Commission} State={pos.State}");
        }
    }
}
