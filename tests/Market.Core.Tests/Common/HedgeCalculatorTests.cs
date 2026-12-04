using Market.Core.Common;

namespace Market.Core.Tests.Common;


[TestFixture]
public class HedgeCalculatorTests
{
    [TestCase(0.01)]
    [TestCase(0.1)]
    [TestCase(0.5)]
    [TestCase(1.0)]
    [TestCase(1.5)]
    [TestCase(2.0)]
    [TestCase(100.0)]
    [TestCase(200.0)]
    public void CanCalulateHedgeWithVariosBeta(double beta)
    {
        var result = HedgeCalculator.CalculateOptimalLots(beta, 1, 1);
        Console.WriteLine(result);
    }

    [TestCase(100.8, 1, 1, 100)]
    [TestCase(100.8, 10, 1, 100)]
    public void CalculateBestApproximation_MySample(double beta, int lotSizeX, int lotSizeY, int maxLotsX)
    {
        var result = HedgeCalculator.CalculateOptimalLots(beta, lotSizeX, lotSizeY, maxLotsX);
        Console.WriteLine(result);
    }

    [Test]
    public void ExactRatio_ReturnsMinimalExactLots()
    {
        // Act
        var result = HedgeCalculator.CalculateOptimalLots(0.5, 10, 1);
        Console.WriteLine(result);

        // Assert
        // qtyX = beta * qtyY, so 1 lot X (10 shares) is hedged by 20 lots Y (20 shares).
        Assert.Multiple(() =>
        {
            Assert.That(result.LotsX, Is.EqualTo(1));
            Assert.That(result.LotsY, Is.EqualTo(20));
        });
    }

    [Test]
    public void LotSizeYGreaterThanLotSizeX_Returns10To1()
    {
        // Act
        var result = HedgeCalculator.CalculateOptimalLots(1.13, 10, 100, 10);
        Console.WriteLine(result);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.LotsX, Is.EqualTo(10));
            Assert.That(result.LotsY, Is.EqualTo(1));
        });
    }

    [Test]
    public void LotSizeXGreaterThanLotSizeY_Returns20To177()
    {
        // Act
        // maxLotsY must be high enough for the Y leg required by qtyX = beta * qtyY.
        var result = HedgeCalculator.CalculateOptimalLots(1.13, 100, 10, 20, 200);
        Console.WriteLine(result);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.LotsX, Is.EqualTo(20));
            Assert.That(result.LotsY, Is.EqualTo(177));
        });
    }

    [Test]
    public void IrrationalRatioPi_FindsClassic22To7Approximation()
    {
        // Act
        // maxLotsX must be at least 22, otherwise the constraint x <= maxLotsX
        // cuts off the classic approximation 22/7 (qtyX / qtyY).
        var result = HedgeCalculator.CalculateOptimalLots(Math.PI, 1, 1, 25);
        Console.WriteLine(result);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.LotsX, Is.EqualTo(22));
            Assert.That(result.LotsY, Is.EqualTo(7));
        });
    }

    [Test]
    public void HigherMaxLotsLimit_FindsMoreAccurateApproximation()
    {
        // Arrange: for Pi with a limit of 500, the loop stops at the first
        // approximation whose relative error is below 0.01% (289 / 92).

        // Act
        var result = HedgeCalculator.CalculateOptimalLots(Math.PI, 1, 1, 500);
        Console.WriteLine(result);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.LotsX, Is.EqualTo(289));
            Assert.That(result.LotsY, Is.EqualTo(92));
        });
    }

    [TestCase(0)]
    [TestCase(0.1)]
    [TestCase(0.5)]
    [TestCase(0.9)]
    [TestCase(1.0)]
    [TestCase(1.4)]
    [TestCase(1.5)]
    [TestCase(1.6)]
    [TestCase(10)]
    [TestCase(12)]
    [TestCase(94)]
    [TestCase(105)]
    [TestCase(105.45)]
    public void CanRoundQty(decimal qty)
    {
        var rounded = ToLots(qty);

        Console.WriteLine($"ActualQty={qty:N6} RoundedQty={rounded}");
    }

    private static int ToLots(decimal quantity) => decimal.ToInt32(decimal.Round(quantity, 0, MidpointRounding.ToZero));

}

