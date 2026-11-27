using System.Text.Json;
using Market.Core.Models;

namespace Market.Core.Tests.Models;

public class OrderBookDepthJsonTests
{
    [Test]
    public void JsonRoundTrip_PreservesOrderBookLevels()
    {
        // Arrange
        var book = new OrderBookDepth(
            new DateTime(2026, 11, 25, 10, 0, 0, DateTimeKind.Utc),
            assetId: 10,
            bids: [new OrderBookLevel(99.5, 1.0), new OrderBookLevel(99.0, 2.0)],
            asks: [new OrderBookLevel(100.5, 1.5)]);

        // Act
        // The Redis publisher sends the book exactly like this — via its runtime type.
        var json = JsonSerializer.Serialize(book, book.GetType());
        var restored = JsonSerializer.Deserialize<OrderBookDepth>(json);

        // Assert
        Assert.That(restored, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(restored!.Bids, Has.Length.EqualTo(2));
            Assert.That(restored.Asks, Has.Length.EqualTo(1));
            Assert.That(restored.Bids[0].Price, Is.EqualTo(99.5));
            Assert.That(restored.Bids[0].Size, Is.EqualTo(1.0));
            Assert.That(restored.Bids[1].Price, Is.EqualTo(99.0));
            Assert.That(restored.Asks[0].Price, Is.EqualTo(100.5));
            Assert.That(restored.Asks[0].Size, Is.EqualTo(1.5));
            Assert.That(restored.MidPrice, Is.EqualTo(100.0));
        });
    }

    [Test]
    public void JsonRoundTrip_PreservesSingleLevel()
    {
        // Arrange
        var level = new OrderBookLevel(101.25, 7.5);

        // Act
        var json = JsonSerializer.Serialize(level);
        var restored = JsonSerializer.Deserialize<OrderBookLevel>(json);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(restored.Price, Is.EqualTo(101.25));
            Assert.That(restored.Size, Is.EqualTo(7.5));
        });
    }
}
