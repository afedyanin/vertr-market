using System.Threading.Channels;
using Market.Core.Models;
using Market.FileWriter.BackgroundServices;
using Market.Infrastructure.FileStore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Market.FileWriter.Tests;

public class OrderBooksFileWriterServiceTests
{
    [Test]
    public void FileWriterSettings_DefaultOutputDirectory_IsBooks()
    {
        Assert.That(new FileWriterSettings().OutputDirectory, Is.EqualTo("books"));
    }

    [Test]
    public void Constructor_UsesConfiguredOutputDirectory()
    {
        var directory = CreateTempDirectory();

        try
        {
            _ = CreateService(directory, out _);

            Assert.That(Directory.Exists(directory), Is.True);
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    [TestCase("")]
    [TestCase("   ")]
    public void Constructor_EmptyOutputDirectory_Throws(string outputDirectory)
    {
        var channel = Channel.CreateUnbounded<OrderBookDepth>();

        Assert.Throws<InvalidOperationException>(() =>
            _ = new OrderBooksFileWriterService(
                channel,
                Options.Create(new FileWriterSettings { OutputDirectory = outputDirectory }),
                NullLoggerFactory.Instance));
    }

    [Test]
    public async Task ExecuteAsync_WritesBooksIntoConfiguredDirectory()
    {
        const int batchSize = 1000;
        var directory = CreateTempDirectory();
        var service = CreateService(directory, out var channel);

        try
        {
            var timestamp = new DateTime(2026, 11, 25, 10, 0, 0, DateTimeKind.Utc);

            for (var i = 0; i < batchSize; i++)
            {
                Assert.That(
                    channel.Writer.TryWrite(new OrderBookDepth(
                        timestamp.AddSeconds(i),
                        assetId: 1,
                        bids: [new OrderBookLevel(99.0, 1.0)],
                        asks: [new OrderBookLevel(101.0, 1.0)])),
                    Is.True);
            }

            await service.StartAsync(CancellationToken.None);

            var filePath = await WaitForFileAsync(directory, TimeSpan.FromSeconds(15));
            await service.StopAsync(CancellationToken.None);

            var books = new List<OrderBookDepth>();

            await foreach (var book in OrderBookFileReader.ReadAsync(filePath))
            {
                books.Add(book);
            }

            Assert.Multiple(() =>
            {
                Assert.That(books, Has.Count.EqualTo(batchSize));
                Assert.That(books[0].AssetId, Is.EqualTo((ushort)1));
                Assert.That(books[0].BestBid, Is.EqualTo(99.0));
                Assert.That(books[^1].BestAsk, Is.EqualTo(101.0));
            });
        }
        finally
        {
            service.Dispose();
            DeleteDirectory(directory);
        }
    }

    private static OrderBooksFileWriterService CreateService(
        string directory,
        out Channel<OrderBookDepth> channel)
    {
        channel = Channel.CreateUnbounded<OrderBookDepth>(new UnboundedChannelOptions
        {
            SingleWriter = true,
            SingleReader = true,
        });

        return new OrderBooksFileWriterService(
            channel,
            Options.Create(new FileWriterSettings { OutputDirectory = directory }),
            NullLoggerFactory.Instance);
    }

    private static async Task<string> WaitForFileAsync(string directory, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            var file = Directory
                .EnumerateFiles(directory, "books_*.bin.gz")
                .FirstOrDefault(path => new FileInfo(path).Length > 0);

            if (file is not null)
            {
                return file;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException($"The order book file did not appear in directory '{directory}' within {timeout}.");
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"filewriter-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        return directory;
    }

    private static void DeleteDirectory(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
