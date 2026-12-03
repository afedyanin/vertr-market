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
        Assert.Multiple(() =>
        {
            Assert.That(result.LotsX, Is.EqualTo(1));
            Assert.That(result.LotsY, Is.EqualTo(5));
        });
    }

    [Test]
    public void LotSizeYGreaterThanLotSizeX_Returns9To1()
    {
        // Act
        var result = HedgeCalculator.CalculateOptimalLots(1.13, 10, 100, 10);
        Console.WriteLine(result);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.LotsX, Is.EqualTo(9));
            Assert.That(result.LotsY, Is.EqualTo(1));
        });
    }

    [Test]
    public void LotSizeXGreaterThanLotSizeY_Returns1To11()
    {
        // Act
        var result = HedgeCalculator.CalculateOptimalLots(1.13, 100, 10, 20);
        Console.WriteLine(result);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.LotsX, Is.EqualTo(1));
            Assert.That(result.LotsY, Is.EqualTo(11));
        });
    }

    [Test]
    public void IrrationalRatioPi_FindsClassic22To7Approximation()
    {
        // Act
        // maxLots must be at least 22, otherwise the constraint x <= maxLots
        // cuts off the classic approximation 22/7.
        var result = HedgeCalculator.CalculateOptimalLots(Math.PI, 1, 1, 25);
        Console.WriteLine(result);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.LotsX, Is.EqualTo(7));
            Assert.That(result.LotsY, Is.EqualTo(22));
        });
    }

    [Test]
    public void HigherMaxLotsLimit_FindsMoreAccurateApproximation()
    {
        // Arrange: for Pi with a limit of 500, the method must find the famous fraction 355 / 113

        // Act
        var result = HedgeCalculator.CalculateOptimalLots(Math.PI, 1, 1, 500);
        Console.WriteLine(result);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.LotsX, Is.EqualTo(113));
            Assert.That(result.LotsY, Is.EqualTo(355));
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

