using Market.Core.FileStore;

namespace Market.Backtest.Tests.Core;

public class OrderBookFileReaderTests
{
    [TestCase("Books\\books_2026-10-05.bin.gz", 5)]
    [TestCase("Books\\books_2026-10-06.bin.gz", 1)]
    [TestCase("Books\\books_2026-11-25.bin.gz", 10)]
    [TestCase("Books\\books_2026-11-26.bin.gz", 10)]
    public async Task CanReadOrderBooks(string filePath, int assetId)
    {
        var books = OrderBookFileReader.ReadAsync(filePath);
        var booksCount = 0;

        await foreach (var book in books)
        {
            if (book.AssetId == (ushort)assetId)
            {
                // Console.WriteLine($"#{booksCount++} {book.Timestamp:O} Bid={book.BestBid:N} Ask={book.BestAsk:N}");
                // var json = JsonSerializer.Serialize(book, book.GetType());
                // Console.WriteLine($"#{booksCount++} {json}");

                Assert.That(book.MidPrice, Is.GreaterThan(0));

                if (booksCount > 1000)
                {
                    break;
                }
            }
        }

        Assert.Pass();
    }
}
