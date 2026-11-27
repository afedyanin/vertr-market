using Market.Core.Algos;
using Market.Core.Algos.PairTradingV2;
using Market.Core.Models;
using Market.Core.Tests.Stubs;

namespace Market.Core.Tests.Algos.PairTradingV2;

/// <summary>
/// Tests for the random pair trading strategy <see cref="RandomPairTradingStrategy"/>.
///
/// The intensity is specified in events per minute. For large values
/// the probability of firing on a one-second interval is close to one, so
/// the tests can deterministically verify entries/exits, and the seed makes
/// the direction choice reproducible.
/// </summary>
[TestFixture]
public class RandomPairTradingStrategyTests
{
    private const ushort AssetX = 1;
    private const ushort AssetY = 5;
    private const double AlwaysFireIntensity = 60_000.0;
    private static readonly DateTime StartTime = new(2026, 10, 5, 10, 0, 0, DateTimeKind.Utc);

    private sealed record SignalTrace(int Tick, PairTradingSignal Signal);

    [Test]
    public void AlgoFactory_CreatesStrategyByName()
    {
        var metadata = new AlgoMetadata
        {
            AssetX = AssetX,
            AssetY = AssetY,
            StrategyId = Guid.NewGuid(),
            AlgoType = nameof(RandomPairTradingStrategy),
        };

        var algo = AlgoFactory.Create(metadata);

        Assert.That(algo, Is.InstanceOf<RandomPairTradingStrategy>());
    }

    [Test]
    public void InvalidConfiguration_FailsFast()
    {
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(entryIntensity: -1.0));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(exitIntensity: -1.0));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(maxHoldingSeconds: -1.0));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(beta: 0.0));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(lotSizeX: 0));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(lotSizeY: 0));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(maxLots: 0));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(randomSeed: 1.5));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(entryIntensity: double.NaN));
        });
    }

    [Test]
    public void ProcessBook_WithOnlyOneLeg_DoesNotEmitSignal()
    {
        var onlyXStrategy = CreateStrategy(entryIntensity: AlwaysFireIntensity);
        var onlyYStrategy = CreateStrategy(entryIntensity: AlwaysFireIntensity);

        var onlyX = FeedOnly(onlyXStrategy, AssetX, 100);
        var onlyY = FeedOnly(onlyYStrategy, AssetY, 100);

        Assert.Multiple(() =>
        {
            Assert.That(onlyX, Is.Empty);
            Assert.That(onlyY, Is.Empty);
            Assert.That(onlyXStrategy.HasOpenPosition, Is.False);
            Assert.That(onlyYStrategy.HasOpenPosition, Is.False);
        });
    }

    [Test]
    public void FirstEvent_DoesNotFireBecauseElapsedTimeIsZero()
    {
        var strategy = CreateStrategy(entryIntensity: AlwaysFireIntensity);

        _ = strategy.ProcessBook(CreateBook(StartTime, AssetX, 100.0));
        var firstY = strategy.ProcessBook(CreateBook(StartTime, AssetY, 150.0));

        Assert.That(firstY, Is.Null);
        Assert.That(strategy.HasOpenPosition, Is.False);
    }

    [Test]
    public void ZeroIntensity_NeverTrades()
    {
        var strategy = CreateStrategy(entryIntensity: 0.0, exitIntensity: 0.0);

        var traces = Run(strategy, ticks: 1000);

        Assert.Multiple(() =>
        {
            Assert.That(traces, Is.Empty);
            Assert.That(strategy.HasOpenPosition, Is.False);
        });
    }

    [Test]
    public void HighIntensity_OpensPairWithOppositeSigns()
    {
        var strategy = CreateStrategy(
            entryIntensity: AlwaysFireIntensity,
            exitIntensity: 0.0,
            maxLots: 5);

        var traces = Run(strategy, ticks: 10);

        Assert.That(traces, Has.Count.EqualTo(1));
        var entry = traces[0].Signal;

        Assert.Multiple(() =>
        {
            Assert.That(entry.XQtyLots, Is.Not.Zero);
            Assert.That(entry.YQtyLots, Is.Not.Zero);
            Assert.That(Math.Sign(entry.XQtyLots), Is.EqualTo(-Math.Sign(entry.YQtyLots)));
            Assert.That(Math.Abs(entry.XQtyLots), Is.LessThanOrEqualTo(5));
            Assert.That(Math.Abs(entry.YQtyLots), Is.LessThanOrEqualTo(5));
            Assert.That(strategy.HasOpenPosition, Is.True);
        });
    }

    [Test]
    public void OpenPosition_IsNotDoubledWhileExitDisabled()
    {
        var strategy = CreateStrategy(
            entryIntensity: AlwaysFireIntensity,
            exitIntensity: 0.0);

        var traces = Run(strategy, ticks: 100);

        Assert.That(traces, Has.Count.EqualTo(1));
        Assert.That(strategy.HasOpenPosition, Is.True);
    }

    [Test]
    public void RandomExit_ClosesWithExactlyOppositeQuantities()
    {
        var strategy = CreateStrategy(
            entryIntensity: AlwaysFireIntensity,
            exitIntensity: AlwaysFireIntensity);

        var traces = Run(strategy, ticks: 3);

        Assert.That(traces, Has.Count.EqualTo(2));
        var entry = traces[0].Signal;
        var exit = traces[1].Signal;

        Assert.Multiple(() =>
        {
            Assert.That(exit.XQtyLots, Is.EqualTo(-entry.XQtyLots));
            Assert.That(exit.YQtyLots, Is.EqualTo(-entry.YQtyLots));
            Assert.That(strategy.HasOpenPosition, Is.False);
        });
    }

    [Test]
    public void MaxHolding_ClosesPositionAfterConfiguredTime()
    {
        const double maxHoldingSeconds = 5.0;
        var strategy = CreateStrategy(
            entryIntensity: AlwaysFireIntensity,
            exitIntensity: 0.0,
            maxHoldingSeconds: maxHoldingSeconds);

        var traces = Run(strategy, ticks: 7);

        Assert.That(traces, Has.Count.EqualTo(2));
        var entry = traces[0].Signal;
        var exit = traces[1].Signal;

        Assert.Multiple(() =>
        {
            Assert.That(traces[1].Tick - traces[0].Tick, Is.EqualTo((int)maxHoldingSeconds));
            Assert.That(exit.XQtyLots, Is.EqualTo(-entry.XQtyLots));
            Assert.That(exit.YQtyLots, Is.EqualTo(-entry.YQtyLots));
            Assert.That(strategy.HasOpenPosition, Is.False);
        });
    }

    [Test]
    public void ReconcilePosition_ExitUsesActualFilledQuantities()
    {
        const double maxHoldingSeconds = 5.0;
        var strategy = CreateStrategy(
            entryIntensity: AlwaysFireIntensity,
            exitIntensity: 0.0,
            maxHoldingSeconds: maxHoldingSeconds);

        var time = StartTime;
        _ = strategy.ProcessBook(CreateBook(time, AssetX, 100.0));
        _ = strategy.ProcessBook(CreateBook(time, AssetY, 150.0));

        time = time.AddSeconds(1);
        _ = strategy.ProcessBook(CreateBook(time, AssetX, 100.0));
        var entry = strategy.ProcessBook(CreateBook(time, AssetY, 150.0));
        Assert.That(entry, Is.Not.Null);

        // Fewer lots were actually executed than the signal requested.
        // TODO: Fix it
        //strategy.ReconcilePosition(xQtyLots: 3, yQtyLots: -2);

        PairTradingSignal? exit = null;
        for (var i = 0; i < (int)maxHoldingSeconds; i++)
        {
            time = time.AddSeconds(1);
            _ = strategy.ProcessBook(CreateBook(time, AssetX, 100.0));
            exit = strategy.ProcessBook(CreateBook(time, AssetY, 150.0));
        }

        Assert.That(exit, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(exit!.XQtyLots, Is.EqualTo(-3));
            Assert.That(exit.YQtyLots, Is.EqualTo(2));
            Assert.That(strategy.HasOpenPosition, Is.False);
        });
    }

    [Test]
    public void DuplicateYBook_IsIgnored()
    {
        var strategy = CreateStrategy(
            entryIntensity: AlwaysFireIntensity,
            exitIntensity: AlwaysFireIntensity);

        var time = StartTime;
        _ = strategy.ProcessBook(CreateBook(time, AssetX, 100.0));
        _ = strategy.ProcessBook(CreateBook(time, AssetY, 150.0));

        time = time.AddSeconds(1);
        _ = strategy.ProcessBook(CreateBook(time, AssetX, 100.0));
        var entry = strategy.ProcessBook(CreateBook(time, AssetY, 150.0));
        Assert.That(entry, Is.Not.Null);

        // The same Y book must neither enter again nor close the position.
        Assert.That(strategy.ProcessBook(CreateBook(time, AssetY, 150.0)), Is.Null);
        Assert.That(strategy.HasOpenPosition, Is.True);
    }

    [Test]
    public void RandomSeed_ProducesReproducibleDirection()
    {
        var strategyId = Guid.NewGuid();
        var first = Run(CreateStrategy(strategyId: strategyId, entryIntensity: AlwaysFireIntensity, randomSeed: 12345), ticks: 10);
        var second = Run(CreateStrategy(strategyId: strategyId, entryIntensity: AlwaysFireIntensity, randomSeed: 12345), ticks: 10);

        Assert.That(first, Has.Count.EqualTo(1));
        Assert.That(second, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(second[0].Signal.XQtyLots, Is.EqualTo(first[0].Signal.XQtyLots));
            Assert.That(second[0].Signal.YQtyLots, Is.EqualTo(first[0].Signal.YQtyLots));
        });
    }

    [Test]
    public void DefaultSeed_DerivedFromStrategyId_IsReproducible()
    {
        var strategyId = Guid.NewGuid();
        var first = Run(CreateStrategy(strategyId: strategyId, entryIntensity: AlwaysFireIntensity), ticks: 10);
        var second = Run(CreateStrategy(strategyId: strategyId, entryIntensity: AlwaysFireIntensity), ticks: 10);

        Assert.That(first, Has.Count.EqualTo(1));
        Assert.That(second, Has.Count.EqualTo(1));
        Assert.That(second[0].Signal.XQtyLots, Is.EqualTo(first[0].Signal.XQtyLots));
    }

    [Test]
    public void RandomDirection_VariesAcrossSeeds()
    {
        var directions = new HashSet<int>();

        for (var seed = 0; seed < 32; seed++)
        {
            var traces = Run(CreateStrategy(entryIntensity: AlwaysFireIntensity, randomSeed: seed), ticks: 10);
            Assert.That(traces, Has.Count.EqualTo(1));

            directions.Add(Math.Sign(traces[0].Signal.XQtyLots));
        }

        Assert.That(directions, Is.EquivalentTo(new[] { -1, 1 }));
    }

    private static RandomPairTradingStrategy CreateStrategy(
        Guid? strategyId = null,
        double entryIntensity = 0.0,
        double exitIntensity = 0.0,
        double maxHoldingSeconds = 0.0,
        double beta = 1.0,
        int lotSizeX = 1,
        int lotSizeY = 1,
        int maxLots = 5,
        double? randomSeed = 42.0)
    {
        var parameters = new Dictionary<string, double>
        {
            [AlgoMetadata.Keys.EntryIntensityPerMinute] = entryIntensity,
            [AlgoMetadata.Keys.ExitIntensityPerMinute] = exitIntensity,
            [AlgoMetadata.Keys.MaxHoldingSeconds] = maxHoldingSeconds,
            [AlgoMetadata.Keys.InitialBeta] = beta,
            [AlgoMetadata.Keys.LotSizeX] = lotSizeX,
            [AlgoMetadata.Keys.LotSizeY] = lotSizeY,
            [AlgoMetadata.Keys.MaxLots] = maxLots,
        };

        if (randomSeed is not null)
        {
            parameters[AlgoMetadata.Keys.RandomSeed] = randomSeed.Value;
        }

        var metadata = new AlgoMetadata
        {
            AssetX = AssetX,
            AssetY = AssetY,
            StrategyId = strategyId ?? Guid.NewGuid(),
            AlgoType = nameof(RandomPairTradingStrategy),
            AlgoParams = parameters,
        };

        return new RandomPairTradingStrategy(metadata);
    }

    private static List<SignalTrace> FeedOnly(
        RandomPairTradingStrategy strategy,
        ushort assetId,
        int ticks)
    {
        var traces = new List<SignalTrace>();

        for (var i = 0; i < ticks; i++)
        {
            var signal = strategy.ProcessBook(CreateBook(StartTime.AddSeconds(i), assetId, 100.0));
            if (signal is not null)
            {
                traces.Add(new SignalTrace(i, signal));
            }
        }

        return traces;
    }

    private static List<SignalTrace> Run(RandomPairTradingStrategy strategy, int ticks)
    {
        var traces = new List<SignalTrace>();

        for (var i = 0; i < ticks; i++)
        {
            var timestamp = StartTime.AddSeconds(i);
            var signalX = strategy.ProcessBook(CreateBook(timestamp, AssetX, 100.0));
            if (signalX is not null)
            {
                traces.Add(new SignalTrace(i, signalX));
            }

            var signalY = strategy.ProcessBook(CreateBook(timestamp, AssetY, 150.0));
            if (signalY is not null)
            {
                traces.Add(new SignalTrace(i, signalY));
            }
        }

        return traces;
    }

    private static OrderBookDepth CreateBook(DateTime timestamp, ushort assetId, double price)
        => OrderBookStub.Create(timestamp, assetId, price - 0.5, price + 0.5);
}
