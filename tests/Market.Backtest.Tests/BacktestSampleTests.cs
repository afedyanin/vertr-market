using Market.Core.FileStore;

namespace Market.Backtest.Tests;

public class BacktestSampleTests
{
    [TestCase("Books\\books_2026-11-27.bin.gz", 10)]
    public async Task CanRunSimpleBacktest(string filePath, int assetId)
    {
        var books = OrderBookFileReader.ReadAsync(filePath);
        var booksCount = 0;

        // TODO: Create strategy

        await foreach (var book in books)
        {
            if (book.AssetId == (ushort)assetId && book.IsValid)
            {
                Console.WriteLine($"#{booksCount++} {book.Timestamp:O} Bid={book.BestBid:N} Ask={book.BestAsk:N} Mid={book.MidPrice:N}");

                if (booksCount > 1000)
                {
                    break;
                }
            }
        }

        Assert.That(booksCount, Is.GreaterThan(0));

    }
}
