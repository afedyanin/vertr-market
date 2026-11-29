using Market.Core.Models;

namespace Market.Infrastructure.Tests;

public class BacktestOrderExecutionTests
{
    private const ushort AssetX = 1;
    private const ushort AssetY = 2;

    private static readonly TestStaticDataProvider DefaultProvider =
        new((AssetX, 1m), (AssetY, 1m));

    [Test]
    public void Execute_BuyWalksAskLevels()
    {
        // Arrange
        var execution = new BacktestOrderExecution(DefaultProvider);
        var signal = CreateSignal(
            xQtyLots: 3,
            yQtyLots: 0,
            bookX: Book(AssetX, bids: [(99, 10)], asks: [(100, 1), (101, 2)]));

        // Act
        var trades = execution.Execute(signal);

        // Assert: one trade per order book level.
        Assert.That(
            trades.Select(t => (t.Qty, t.Price)),
            Is.EqualTo(new[] { (1m, 100m), (2m, 101m) }));
    }

    [Test]
    public void Execute_ReportsTradesInPieces_UsingProviderLotSizes()
    {
        // Arrange: signals are sized in lots, trades must be reported in pieces.
        var execution = new BacktestOrderExecution(
            new TestStaticDataProvider((AssetX, 10m), (AssetY, 100m)),
            new BacktestExecutionOptions());
        var signal = CreateSignal(
            xQtyLots: 3,
            yQtyLots: -2,
            bookX: Book(AssetX, bids: [(99, 10)], asks: [(100, 10)]),
            bookY: Book(AssetY, bids: [(200, 10)], asks: [(201, 10)]));

        // Act
        var trades = execution.Execute(signal);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(trades.Single(trade => trade.AssetId == AssetX).Qty, Is.EqualTo(30m));
            Assert.That(trades.Single(trade => trade.AssetId == AssetY).Qty, Is.EqualTo(-200m));
        });
    }

    [Test]
    public void Execute_CommissionIsCalculatedFromPieceVolume()
    {
        // Arrange: 1 lot of 10 pieces at 100 costs 1000; 0.1% commission is 1.
        var execution = new BacktestOrderExecution(
            new TestStaticDataProvider((AssetX, 10m), (AssetY, 1m)),
            new BacktestExecutionOptions
            {
                CommissionPercent = 0.1,
            });
        var signal = CreateSignal(
            xQtyLots: 1,
            yQtyLots: 0,
            bookX: Book(AssetX, bids: [(99, 10)], asks: [(100, 10)]));

        // Act
        var trades = execution.Execute(signal);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(trades, Has.Length.EqualTo(1));
            Assert.That(trades[0].Qty, Is.EqualTo(10m));
            Assert.That(trades[0].Commission, Is.EqualTo(1m));
        });
    }

    [Test]
    public void Execute_DifferentSignals_ResolvesLotSizesPerSignal()
    {
        // Arrange: one emulator serves strategies trading different instruments.
        const ushort otherAssetX = 3;
        const ushort otherAssetY = 4;

        var execution = new BacktestOrderExecution(new TestStaticDataProvider(
            (AssetX, 10m),
            (AssetY, 100m),
            (otherAssetX, 2m),
            (otherAssetY, 7m)));

        // Act
        var first = execution.Execute(CreateSignal(
            xQtyLots: 1,
            yQtyLots: -1,
            bookX: Book(AssetX, bids: [(99, 10)], asks: [(100, 10)]),
            bookY: Book(AssetY, bids: [(200, 10)], asks: [(201, 10)])));

        var second = execution.Execute(CreateSignal(
            xQtyLots: 1,
            yQtyLots: -1,
            bookX: Book(otherAssetX, bids: [(9, 10)], asks: [(10, 10)]),
            bookY: Book(otherAssetY, bids: [(20, 10)], asks: [(21, 10)])));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(first.Single(trade => trade.AssetId == AssetX).Qty, Is.EqualTo(10m));
            Assert.That(first.Single(trade => trade.AssetId == AssetY).Qty, Is.EqualTo(-100m));
            Assert.That(second.Single(trade => trade.AssetId == otherAssetX).Qty, Is.EqualTo(2m));
            Assert.That(second.Single(trade => trade.AssetId == otherAssetY).Qty, Is.EqualTo(-7m));
        });
    }

    [Test]
    public void Execute_SellWalksBidLevels()
    {
        // Arrange
        var execution = new BacktestOrderExecution(DefaultProvider);
        var signal = CreateSignal(
            xQtyLots: 0,
            yQtyLots: -2,
            bookY: Book(AssetY, bids: [(99, 1), (98, 1)], asks: [(100, 10)]));

        // Act
        var trades = execution.Execute(signal);

        // Assert
        Assert.That(
            trades.Select(t => (t.Qty, t.Price)),
            Is.EqualTo(new[] { (-1m, 99m), (-1m, 98m) }));
    }

    [Test]
    public void Execute_SlippageWorsensBuyAndSellPrices()
    {
        // Arrange
        var execution = new BacktestOrderExecution(DefaultProvider, slippagePercent: 1.0, commissionPercent: 0);
        var signal = CreateSignal(
            xQtyLots: 1,
            yQtyLots: -1,
            bookX: Book(AssetX, bids: [(99, 10)], asks: [(100, 10)]),
            bookY: Book(AssetY, bids: [(200, 10)], asks: [(201, 10)]));

        // Act
        var trades = execution.Execute(signal);

        // Assert: the buy is 1% more expensive, the sell is 1% cheaper.
        Assert.That(
            trades.Select(t => (t.AssetId, t.Qty, t.Price)),
            Is.EqualTo(new[]
            {
                (AssetX, 1m, 101m),
                (AssetY, -1m, 198m),
            }));
    }

    [Test]
    public void Execute_CommissionIsReportedAsSeparateField()
    {
        // Arrange
        var execution = new BacktestOrderExecution(DefaultProvider, slippagePercent: 0, commissionPercent: 0.1);
        var signal = CreateSignal(
            xQtyLots: 1,
            yQtyLots: -1,
            bookX: Book(AssetX, bids: [(99, 10)], asks: [(100, 10)]),
            bookY: Book(AssetY, bids: [(100, 10)], asks: [(101, 10)]));

        // Act
        var trades = execution.Execute(signal);

        // Assert: the price does not change, commission is 0.1% of 100 = 0.1.
        Assert.Multiple(() =>
        {
            Assert.That(trades[0].Price, Is.EqualTo(100m));
            Assert.That(trades[0].Commission, Is.EqualTo(0.1m));
            Assert.That(trades[1].Price, Is.EqualTo(100m));
            Assert.That(trades[1].Commission, Is.EqualTo(0.1m));
        });
    }

    [Test]
    public void Execute_SlippageAndCommissionAreAppliedIndependently()
    {
        // Arrange
        var execution = new BacktestOrderExecution(DefaultProvider, slippagePercent: 1.0, commissionPercent: 0.1);
        var signal = CreateSignal(
            xQtyLots: 1,
            yQtyLots: -1,
            bookX: Book(AssetX, bids: [(99, 10)], asks: [(100, 10)]),
            bookY: Book(AssetY, bids: [(100, 10)], asks: [(101, 10)]));

        // Act
        var trades = execution.Execute(signal);

        // Assert: slippage changes the price, and commission is calculated from it.
        Assert.Multiple(() =>
        {
            Assert.That(trades[0].Price, Is.EqualTo(101m));
            Assert.That(trades[0].Commission, Is.EqualTo(101m * 0.001m));
            Assert.That(trades[1].Price, Is.EqualTo(99m));
            Assert.That(trades[1].Commission, Is.EqualTo(99m * 0.001m));
        });
    }

    [Test]
    public void Execute_WhenBookLiquidityIsInsufficient_PartiallyFillsOrder()
    {
        // Arrange
        var execution = new BacktestOrderExecution(DefaultProvider);
        var signal = CreateSignal(
            xQtyLots: 5,
            yQtyLots: 0,
            bookX: Book(AssetX, bids: [(99, 10)], asks: [(100, 2)]));

        // Act
        var trades = execution.Execute(signal);

        // Assert: only 2 lots out of 5 were executed.
        Assert.Multiple(() =>
        {
            Assert.That(trades.Sum(t => t.Qty), Is.EqualTo(2m));
            Assert.That(trades, Has.Length.EqualTo(1));
            Assert.That(trades[0].Price, Is.EqualTo(100m));
        });
    }

    [Test]
    public void Execute_MaxTradeLots_SplitsFillIntoMultipleTrades()
    {
        // Arrange
        var execution = new BacktestOrderExecution(DefaultProvider, new BacktestExecutionOptions
        {
            MaxTradeLots = 1,
        });
        var signal = CreateSignal(
            xQtyLots: 4,
            yQtyLots: 0,
            bookX: Book(AssetX, bids: [(99, 10)], asks: [(100, 5)]));

        // Act
        var trades = execution.Execute(signal);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(trades, Has.Length.EqualTo(4));
            Assert.That(trades.Select(t => t.Qty), Is.All.EqualTo(1m));
            Assert.That(trades.Select(t => t.Price), Is.All.EqualTo(100m));
        });
    }

    [Test]
    public void Execute_MaxLevelParticipation_LimitsAvailableLiquidity()
    {
        // Arrange
        var execution = new BacktestOrderExecution(DefaultProvider, new BacktestExecutionOptions
        {
            MaxLevelParticipation = 0.5,
        });
        var signal = CreateSignal(
            xQtyLots: 10,
            yQtyLots: 0,
            bookX: Book(AssetX, bids: [(99, 10)], asks: [(100, 10)]));

        // Act
        var trades = execution.Execute(signal);

        // Assert: half of the level is available — 5 lots.
        Assert.That(trades.Sum(t => t.Qty), Is.EqualTo(5m));
    }

    [Test]
    public void Execute_BothLegsAreFilledIndependently()
    {
        // Arrange
        var execution = new BacktestOrderExecution(DefaultProvider);
        var signal = CreateSignal(
            xQtyLots: 2,
            yQtyLots: -3,
            bookX: Book(AssetX, bids: [(99, 10)], asks: [(100, 10)]),
            bookY: Book(AssetY, bids: [(200, 10)], asks: [(201, 10)]));

        // Act
        var trades = execution.Execute(signal);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(trades.Where(t => t.AssetId == AssetX).Sum(t => t.Qty), Is.EqualTo(2m));
            Assert.That(trades.Where(t => t.AssetId == AssetY).Sum(t => t.Qty), Is.EqualTo(-3m));
        });
    }

    [Test]
    public void Execute_ZeroQuantities_ReturnNoTrades()
    {
        var execution = new BacktestOrderExecution(DefaultProvider);

        var trades = execution.Execute(CreateSignal(xQtyLots: 0, yQtyLots: 0));

        Assert.That(trades, Is.Empty);
    }

    [Test]
    public void Execute_MissingBookSide_ReturnsNoTradesForThatLeg()
    {
        // Arrange: a buy needs asks, but there are none.
        var execution = new BacktestOrderExecution(DefaultProvider);
        var signal = CreateSignal(
            xQtyLots: 1,
            yQtyLots: 0,
            bookX: Book(AssetX, bids: [(99, 10)], asks: []));

        // Act
        var trades = execution.Execute(signal);

        // Assert
        Assert.That(trades, Is.Empty);
    }

    [Test]
    public void Execute_SkipsInvalidPriceLevels()
    {
        // Arrange
        var execution = new BacktestOrderExecution(DefaultProvider);
        var signal = CreateSignal(
            xQtyLots: 1,
            yQtyLots: 0,
            bookX: Book(AssetX, bids: [(99, 10)], asks: [(0, 5), (100, 1)]));

        // Act
        var trades = execution.Execute(signal);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(trades, Has.Length.EqualTo(1));
            Assert.That(trades[0].Price, Is.EqualTo(100m));
        });
    }

    [Test]
    public void Execute_ProducesDeterministicAndUniqueTradeIds()
    {
        // Arrange
        var execution = new BacktestOrderExecution(DefaultProvider, new BacktestExecutionOptions
        {
            MaxTradeLots = 1,
        });
        var signal = CreateSignal(
            xQtyLots: 3,
            yQtyLots: 0,
            bookX: Book(AssetX, bids: [(99, 10)], asks: [(100, 3)]));

        // Act
        var first = execution.Execute(signal);
        var second = execution.Execute(signal);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(first.Select(t => t.TradeId), Is.Unique);
            Assert.That(first.Select(t => t.TradeId), Is.EqualTo(second.Select(t => t.TradeId)));
            Assert.That(first.Select(t => t.OrderId).Distinct(), Has.Exactly(1).Items);
        });
    }

    [TestCase(-1.0, 0.0)]
    [TestCase(0.0, -1.0)]
    [TestCase(100.0, 0.0)]
    [TestCase(0.0, 100.0)]
    [TestCase(double.NaN, 0.0)]
    public void Constructor_InvalidPercents_Throw(double slippagePercent, double commissionPercent)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => _ = new BacktestOrderExecution(
                DefaultProvider,
                slippagePercent,
                commissionPercent));
    }

    [Test]
    public void Constructor_InvalidOptions_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = new BacktestOrderExecution(
                DefaultProvider,
                new BacktestExecutionOptions { MaxTradeLots = -1 }));

            Assert.Throws<ArgumentOutOfRangeException>(() => _ = new BacktestOrderExecution(
                DefaultProvider,
                new BacktestExecutionOptions { MaxLevelParticipation = 0 }));

            Assert.Throws<ArgumentOutOfRangeException>(() => _ = new BacktestOrderExecution(
                DefaultProvider,
                new BacktestExecutionOptions { MaxLevelParticipation = 1.01 }));

            Assert.Throws<ArgumentNullException>(() => _ = new BacktestOrderExecution(
                null!,
                new BacktestExecutionOptions()));

            Assert.Throws<ArgumentNullException>(() => _ = new BacktestOrderExecution(
                DefaultProvider,
                null!));
        });
    }

    [Test]
    public void Execute_UnknownAsset_Throws()
    {
        // Arrange
        var execution = new BacktestOrderExecution(
            new TestStaticDataProvider((AssetY, 1m)));
        var signal = CreateSignal(xQtyLots: 1, yQtyLots: 0);

        // Act & Assert
        var exception = Assert.Throws<InvalidOperationException>(() => execution.Execute(signal));
        Assert.That(exception!.Message, Does.Contain(AssetX.ToString()));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(1.5)]
    public void Execute_InvalidLotSize_Throws(double lotSize)
    {
        // Arrange
        var execution = new BacktestOrderExecution(
            new TestStaticDataProvider((AssetX, (decimal)lotSize), (AssetY, 1m)));
        var signal = CreateSignal(xQtyLots: 1, yQtyLots: 0);

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => execution.Execute(signal));
    }

    private static PairTradingSignal CreateSignal(
        int xQtyLots,
        int yQtyLots,
        OrderBookDepth? bookX = null,
        OrderBookDepth? bookY = null)
        => new()
        {
            StrategyId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            BookX = bookX ?? Book(AssetX, bids: [(99, 10)], asks: [(100, 10)]),
            BookY = bookY ?? Book(AssetY, bids: [(199, 10)], asks: [(200, 10)]),
            XQtyLots = xQtyLots,
            YQtyLots = yQtyLots,
        };

    private static OrderBookDepth Book(
        ushort assetId,
        (double Price, double Size)[] bids,
        (double Price, double Size)[] asks)
        => new(
            new DateTime(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc),
            assetId,
            [.. bids.Select(level => new OrderBookLevel(level.Price, level.Size))],
            [.. asks.Select(level => new OrderBookLevel(level.Price, level.Size))]);
}
