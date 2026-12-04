using Market.Core.Models;

namespace Market.Core.Tests.Models;

public class PositionTests
{
    [Test]
    public void CanProcessPosition()
    {
        var pos = new Position();
        PrintStatus(pos, "Initialization");

        // 1. Buy 10 shares at $100
        pos.Update(10, 100);
        PrintStatus(pos, "Buy 10 @ 100"); // Expect Long, Qty: 10, Price: 100, Cash: -1000

        // 2. Buy 5 more shares at $115 (averaging)
        pos.Update(5, 115);
        PrintStatus(pos, "Buy 5 @ 115");  // Expect Long, Qty: 15, Price: 105, Cash: -1575

        // 3. Sell 5 shares at $120 (partial close)
        pos.Update(-5, 120);
        PrintStatus(pos, "Sell 5 @ 120"); // Expect Long, Qty: 10, Price: 105 (unchanged), Cash: -975

        // 4. Sell 10 more shares at $130 (exit to cash)
        pos.Update(-10, 130);
        PrintStatus(pos, "Sell 10 @ 130"); // Expect None, Qty: 0, Price: 0, Cash: +325 (net profit)

        // 5. Short 10 shares at $90
        pos.Update(-10, 90);
        PrintStatus(pos, "Sell 10 @ 90");  // Expect Short, Qty: -10, Price: 90, Cash: +1225

        // 6. Reversal: Buy 15 shares at once at $95
        pos.Update(15, 95);
        PrintStatus(pos, "Buy 15 @ 95");   // Expect Long, Qty: 5, Price: 95, Cash: -200
    }

    [Test]
    public void UpdateCommission_AccumulatesWithoutChangingCash()
    {
        // Arrange
        var pos = new Position();

        // Act
        pos.Update(10, 100);
        pos.Update(-4, 110);
        pos.UpdateCommission(2m);
        pos.UpdateCommission(0.5m);

        // Assert
        // Commission is accumulated separately and must not affect cash.
        Assert.Multiple(() =>
        {
            Assert.That(pos.Commission, Is.EqualTo(2.5m));
            Assert.That(pos.Cash, Is.EqualTo(-560m));
            Assert.That(pos.Quantity, Is.EqualTo(6m));
        });
    }

    [Test]
    public void Update_NonPositivePrice_Throws()
    {
        var pos = new Position();

        Assert.Throws<ArgumentException>(() => pos.Update(1, 0));
    }

    private static void PrintStatus(Position position, string action)
    {
        Console.WriteLine($"After [{action}]: State={position.State,-5} | Qty={position.Quantity,-4} | AvgPrice={position.Price,-6} | Cash={position.Cash}");
    }
}
