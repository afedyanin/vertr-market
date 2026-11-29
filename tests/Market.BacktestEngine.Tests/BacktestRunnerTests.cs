using Market.Core.Algos.PairTradingV2;
using Market.Core.Models;
using Market.Infrastructure;

namespace Market.BacktestEngine.Tests;

public class BacktestRunnerTests
{
    private const ushort AssetX = 1;
    private const ushort AssetY = 5;
    private static readonly DateTime StartTime = new(2026, 10, 5, 10, 0, 0, DateTimeKind.Utc);

    private static readonly TestStaticDataProvider DefaultProvider =
        new((AssetX, 1m), (AssetY, 1m));

    [Test]
    public async Task RunAsync_SyntheticPair_ClosesOpenPositionAtEnd()
    {
        // Arrange: a flat market, then a spike on Y. There is no data after the spike,
        // so the position must be closed at the last usable order book.
        var strategy = CreateStrategy(DefaultProvider);
        var books = new List<OrderBookDepth>();

        for (var i = 0; i < 200; i++)
        {
            var timestamp = StartTime.AddSeconds(i);
            books.Add(Book(timestamp, AssetX, bid: 99, ask: 101));
            books.Add(Book(timestamp, AssetY, bid: 149, ask: 151));
        }

        var spikeTime = StartTime.AddSeconds(200);
        books.Add(Book(spikeTime, AssetX, bid: 99, ask: 101));
        books.Add(Book(spikeTime, AssetY, bid: 155, ask: 157));

        var emptyTime = spikeTime.AddMilliseconds(1);
        books.Add(new OrderBookDepth(emptyTime, AssetX, [], []));
        books.Add(new OrderBookDepth(emptyTime, AssetY, [], []));

        var request = new BacktestRequest(
            strategy,
            AsAsync(books),
            DefaultProvider,
            new BacktestExecutionOptions
            {
                SlippagePercent = 1.0,
                CommissionPercent = 0.1,
            });

        // Act
        var result = await BacktestRunner.RunAsync(request);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.ProcessedBooks, Is.EqualTo(books.Count));
            Assert.That(result.SignalCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(result.LiquidationTradeCount, Is.EqualTo(2));
            Assert.That(result.Portfolio.Commission, Is.GreaterThan(0m));
            Assert.That(strategy.HasOpenPosition, Is.False);

            Assert.That(
                result.Portfolio.Positions.Select(position => position.Quantity),
                Is.All.Zero);
        });

        // X was closed by selling at bid 99 with 1% slippage,
        // Y by buying at ask 157 with 1% slippage.
        var liquidation = result.Portfolio.Trades
            .Skip(result.Portfolio.Trades.Length - result.LiquidationTradeCount)
            .ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(liquidation.Single(t => t.AssetId == AssetX).Price, Is.EqualTo(99m * 0.99m));
            Assert.That(liquidation.Single(t => t.AssetId == AssetY).Price, Is.EqualTo(157m * 1.01m));
        });
    }

    [Test]
    public async Task RunAsync_FiltersBooksByDateRange()
    {
        // Arrange
        var books = new List<OrderBookDepth>
        {
            Book(StartTime, AssetX, bid: 99, ask: 101),
            Book(StartTime.AddHours(1), AssetX, bid: 99, ask: 101),
            Book(StartTime.AddHours(2), AssetX, bid: 99, ask: 101),
        };

        var algo = new NullAlgo(Guid.NewGuid());

        // Act: bounds are inclusive.
        var result = await BacktestRunner.RunAsync(
            new BacktestRequest(
                algo,
                AsAsync(books),
                DefaultProvider,
                new BacktestExecutionOptions(),
                StartTime.AddHours(1),
                StartTime.AddHours(2)));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.ProcessedBooks, Is.EqualTo(2));
            Assert.That(result.SignalCount, Is.Zero);
            Assert.That(result.Portfolio.Trades, Is.Empty);
        });
    }

    [Test]
    public async Task RunAsync_SinglePointDateRange_IncludesBoundaryBook()
    {
        var books = new List<OrderBookDepth>
        {
            Book(StartTime, AssetX, bid: 99, ask: 101),
            Book(StartTime.AddMinutes(1), AssetX, bid: 99, ask: 101),
        };

        var result = await BacktestRunner.RunAsync(
            new BacktestRequest(
                new NullAlgo(Guid.NewGuid()),
                AsAsync(books),
                DefaultProvider,
                new BacktestExecutionOptions(),
                StartTime,
                StartTime));

        Assert.That(result.ProcessedBooks, Is.EqualTo(1));
    }

    [Test]
    public async Task RunAsync_WithoutSignals_ReturnsEmptyPortfolio()
    {
        var books = new List<OrderBookDepth>
        {
            Book(StartTime, AssetX, bid: 99, ask: 101),
        };

        var result = await BacktestRunner.RunAsync(
            new BacktestRequest(
                new NullAlgo(Guid.NewGuid()),
                AsAsync(books),
                DefaultProvider,
                new BacktestExecutionOptions()));

        Assert.Multiple(() =>
        {
            Assert.That(result.ProcessedBooks, Is.EqualTo(1));
            Assert.That(result.SignalCount, Is.Zero);
            Assert.That(result.LiquidationTradeCount, Is.Zero);
            Assert.That(result.Portfolio.Trades, Is.Empty);
            Assert.That(result.Portfolio.Positions, Is.Empty);
        });
    }

    [Test]
    public async Task RunAsync_RandomPairStrategy_TradesAndEndsFlat()
    {
        // Arrange: high entry/exit intensity and a reproducible seed.
        var provider = new TestStaticDataProvider((AssetX, 2m), (AssetY, 5m));
        var strategy = new RandomPairTradingStrategy(
            new AlgoMetadata
            {
                StrategyId = Guid.NewGuid(),
                AssetX = AssetX,
                AssetY = AssetY,
                AlgoType = nameof(RandomPairTradingStrategy),
                AlgoParams = new Dictionary<string, double>
                {
                    [AlgoMetadata.Keys.EntryIntensityPerMinute] = 60_000.0,
                    [AlgoMetadata.Keys.ExitIntensityPerMinute] = 60_000.0,
                    [AlgoMetadata.Keys.MaxLots] = 3,
                    [AlgoMetadata.Keys.RandomSeed] = 42,
                },
            },
            provider);

        var books = new List<OrderBookDepth>();
        for (var i = 0; i < 60; i++)
        {
            var timestamp = StartTime.AddSeconds(i);
            books.Add(Book(timestamp, AssetX, bid: 99, ask: 101));
            books.Add(Book(timestamp, AssetY, bid: 149, ask: 151));
        }

        // Act
        var result = await BacktestRunner.RunAsync(
            new BacktestRequest(
                strategy,
                AsAsync(books),
                provider,
                new BacktestExecutionOptions()));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.SignalCount, Is.GreaterThan(0));
            Assert.That(result.TradeCount, Is.GreaterThan(0));
            Assert.That(result.Portfolio.Trades.Any(trade => trade.Qty > 0), Is.True);
            Assert.That(result.Portfolio.Trades.Any(trade => trade.Qty < 0), Is.True);
            Assert.That(result.Portfolio.Trades
                .Where(trade => trade.AssetId == AssetX)
                .All(trade => trade.Qty % 2m == 0m), Is.True,
                "X trades must be reported in pieces and be multiples of the X lot size");
            Assert.That(result.Portfolio.Trades
                .Where(trade => trade.AssetId == AssetY)
                .All(trade => trade.Qty % 5m == 0m), Is.True,
                "Y trades must be reported in pieces and be multiples of the Y lot size");
            Assert.That(result.Portfolio.Positions.Select(position => position.Quantity), Is.All.Zero);
            Assert.That(strategy.HasOpenPosition, Is.False);
        });
    }

    private static KalmanFilterBasicStrategy CreateStrategy(TestStaticDataProvider provider)
        => new(
            new AlgoMetadata
            {
                StrategyId = Guid.NewGuid(),
                AssetX = AssetX,
                AssetY = AssetY,
                AlgoType = nameof(KalmanFilterBasicStrategy),
                AlgoParams = new Dictionary<string, double>
                {
                    [AlgoMetadata.Keys.EntryThreshold] = 1.0,
                    [AlgoMetadata.Keys.ExitThreshold] = 0.3,
                    [AlgoMetadata.Keys.WarmupTicks] = 0,
                },
            },
            provider);

    private static OrderBookDepth Book(DateTime timestamp, ushort assetId, double bid, double ask)
        => new(
            timestamp,
            assetId,
            [new OrderBookLevel(bid, 100)],
            [new OrderBookLevel(ask, 100)]);

    private static async IAsyncEnumerable<OrderBookDepth> AsAsync(IEnumerable<OrderBookDepth> books)
    {
        foreach (var book in books)
        {
            yield return book;
        }

        await Task.CompletedTask;
    }

    private sealed class NullAlgo(Guid strategyId) : IPairTradingAlgo
    {
        public Guid StrategyId { get; } = strategyId;
        public ushort AssetX => BacktestRunnerTests.AssetX;
        public ushort AssetY => BacktestRunnerTests.AssetY;

        public PairTradingSignal? ProcessBook(OrderBookDepth book) => null;
    }
}
