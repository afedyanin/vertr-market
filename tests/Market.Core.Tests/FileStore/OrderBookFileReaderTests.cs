using Market.Core.FileStore;

namespace Market.Core.Tests.FileStore;

public class OrderBookFileReaderTests
{
    [TestCase("Books\\books_2026-11-27.bin.gz", 10)]
    public async Task CanReadOrderBooks(string filePath, int assetId)
    {
        var books = OrderBookFileReader.ReadAsync(filePath);
        var booksCount = 0;

        await foreach (var book in books)
        {
            if (book.AssetId == (ushort)assetId && book.IsValid)
            {
                // Console.WriteLine($"#{booksCount++} {book.Timestamp:O} Bid={book.BestBid:N} Ask={book.BestAsk:N} Mid={book.MidPrice:N}");
                // var json = JsonSerializer.Serialize(book, book.GetType());
                // Console.WriteLine($"#{booksCount++} {json}");

                if (booksCount > 1000)
                {
                    break;
                }
            }
        }

        Assert.That(booksCount, Is.GreaterThan(0));
    }
}
