using Market.Core.Algos;
using Market.Core.FileStore;

namespace Market.Backtest.Tests;

public class BacktestSampleTests
{
    [TestCase("Books\\books_2026-11-27.bin.gz", "Strategies\\basic_01.json")]
    public async Task CanRunSimpleBacktest(string booksFilePath, string strategyFilePath)
    {
        var books = OrderBookFileReader.ReadAsync(booksFilePath);
        var algoMetadata = AlgoMetadataLoader.Load(strategyFilePath);
        var strategy = AlgoFactory.Create(algoMetadata);

        var booksCount = 0;
        var signalsCount = 0;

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

            if (signal is not null)
            {
                Console.WriteLine($"#{signalsCount++} Time={book.Timestamp:O} XQty={signal.XQtyLots} YQty={signal.YQtyLots}");
            }

            if (booksCount++ > 1000)
            {
                break;
            }
        }

        Assert.That(booksCount, Is.GreaterThan(0));
    }
}
