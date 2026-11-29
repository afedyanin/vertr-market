using Market.Core.Algos;
using Market.Core.Algos.Common;
using Market.Core.Algos.PairTradingV2;
using Market.Core.Models;
using Market.Core.Tests.Stubs;

namespace Market.Core.Tests.Algos.PairTradingV2;

/// <summary>
/// Tests for <see cref="KalmanFilterBasicStrategy"/> on synthetic data.
///
/// The strategy updates the filter only on a Y event (model
/// <c>PriceY = Beta * PriceX + Alpha</c>), so an X book alone
/// must not produce a signal. Entry/exit thresholds in the tests are chosen
/// for the scenario to verify entry, exit and protection logic.
/// </summary>
[TestFixture]
public class KalmanFilterBasicStrategyTests
{
    private const ushort AssetX = 1;
    private const ushort AssetY = 5;
    private static readonly DateTime StartTime = new(2026, 10, 6, 10, 0, 0, DateTimeKind.Utc);

    private sealed record SignalTrace(int Tick, PairTradingSignal Signal);

    [Test]
    public void ProcessBook_WithOnlyOneLeg_DoesNotEmitSignal()
    {
        // Arrange
        var strategy = CreateStrategy();
        var signals = new List<PairTradingSignal>();

        // Act: feed only X
        for (var i = 0; i < 50; i++)
        {
            var book = CreateBook(StartTime.AddSeconds(i), AssetX, 100 + i, 100 + i);
            var signal = strategy.ProcessBook(book);
            if (signal is not null)
            {
                signals.Add(signal);
            }
        }

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(signals, Is.Empty);
            Assert.That(strategy.HasOpenPosition, Is.False);
        });
    }

    [Test]
    public void ProcessBook_InvalidOrForeignBook_IsIgnored()
    {
        // Arrange
        var strategy = CreateStrategy();
        var timestamp = StartTime;
        var emptyBook = new OrderBookDepth(timestamp, AssetX, [], []);
        var oneSidedBook = new OrderBookDepth(timestamp, AssetX, [new OrderBookLevel(99.0, 1)], []);
        var foreignBook = CreateBook(timestamp, 999, 100.0, 100.0);
        var yBook = CreateBook(timestamp, AssetY, 150.0, 150.0);

        // Act & Assert: invalid/foreign order books must not create a signal
        Assert.Multiple(() =>
        {
            Assert.That(strategy.ProcessBook(emptyBook), Is.Null);
            Assert.That(strategy.ProcessBook(oneSidedBook), Is.Null);
            Assert.That(strategy.ProcessBook(foreignBook), Is.Null);
        });

        // After an invalid X, a valid Y still does not form a pair
        Assert.That(strategy.ProcessBook(yBook), Is.Null);
        Assert.That(strategy.HasOpenPosition, Is.False);
    }

    [Test]
    public void AlgoFactory_CreatesStrategyByName()
    {
        // Arrange
        var metadata = new AlgoMetadata
        {
            AssetX = AssetX,
            AssetY = AssetY,
            StrategyId = Guid.NewGuid(),
            AlgoType = nameof(KalmanFilterBasicStrategy),
        };

        // Act
        var algo = AlgoFactory.Create(metadata);

        // Assert
        Assert.That(algo, Is.InstanceOf<KalmanFilterBasicStrategy>());
    }

    [Test]
    public void InvalidConfiguration_FailsFast()
    {
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(entryThreshold: 1.0, exitThreshold: 1.0));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(lotSizeX: 0));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(lotSizeY: 0));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(maxLots: 0));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(delta: 0.0));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(delta: 1.0));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(obsNoise: 0.0));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateStrategy(priceRatio: 0.0));
        });
    }

    [Test]
    public void WarmupTicks_PreventsTradingBeforeConfiguredNumber()
    {
        // Arrange
        const int warmupTicks = 100;
        var data = SyntheticMarketDataGenerator.GenerateStationaryPair(
            steps: 800,
            trueBeta: 1.5,
            trueAlpha: 10.0,
            noiseStdDev: 1.0);

        var strategy = CreateStrategy(
            entryThreshold: 0.5,
            exitThreshold: 0.1,
            warmupTicks: warmupTicks);

        // Act
        var traces = Run(strategy, ToPrices(data));

        // Assert
        Assert.That(traces, Is.Not.Empty);
        Assert.That(traces.All(t => t.Tick >= warmupTicks), Is.True,
            $"Signal detected before warm-up finished: tick={traces[0].Tick}");
    }

    [Test]
    public void DuplicateYBook_IsIgnoredAndDoesNotClosePositionImmediately()
    {
        // Arrange: a constant series, then a spike in Y
        var strategy = CreateStrategy(entryThreshold: 1.0, exitThreshold: 0.3, warmupTicks: 0);
        var time = StartTime;

        for (var i = 0; i < 200; i++)
        {
            _ = strategy.ProcessBook(CreateBook(time, AssetX, 100.0, 100.0));
            _ = strategy.ProcessBook(CreateBook(time, AssetY, 150.0, 150.0));
            time = time.AddSeconds(1);
        }

        var bookX = CreateBook(time, AssetX, 100.0, 100.0);
        var bookY = CreateBook(time, AssetY, 156.0, 156.0);

        // Act
        Assert.That(strategy.ProcessBook(bookX), Is.Null);
        var entry = strategy.ProcessBook(bookY);

        // Assert: entry occurred, and a repeated Y book with the same timestamp
        // does not update the filter and does not close the position with the same event.
        Assert.That(entry, Is.Not.Null);
        Assert.That(strategy.HasOpenPosition, Is.True);
        Assert.That(strategy.ProcessBook(bookY), Is.Null);
        Assert.That(strategy.HasOpenPosition, Is.True);
    }

    [Test]
    public void TimeStop_ClosesPositionAfterMaxHolding()
    {
        // Arrange
        const int spikeStep = 200;
        const double maxHoldingSeconds = 5.0;

        var prices = new List<(double X, double Y)>();
        for (var i = 0; i < 400; i++)
        {
            prices.Add((100.0, i == spikeStep ? 156.0 : 150.0));
        }

        var strategy = CreateStrategy(
            entryThreshold: 1.0,
            exitThreshold: 0.0,
            warmupTicks: 0,
            maxHoldingSeconds: maxHoldingSeconds);

        // Act
        var traces = Run(strategy, prices);

        // Assert
        Assert.That(traces, Has.Count.EqualTo(2));
        var entry = traces[0].Signal;
        var exit = traces[1].Signal;

        Assert.Multiple(() =>
        {
            Assert.That(traces[0].Tick, Is.EqualTo(spikeStep));
            Assert.That(traces[1].Tick, Is.EqualTo(spikeStep + (int)maxHoldingSeconds));
            Assert.That(exit.XQtyLots, Is.EqualTo(-entry.XQtyLots));
            Assert.That(exit.YQtyLots, Is.EqualTo(-entry.YQtyLots));
            Assert.That(strategy.HasOpenPosition, Is.False);
        });
    }

    [Test]
    public void ReconcilePosition_IsUsedForExitQuantities()
    {
        // Arrange
        const int spikeStep = 200;
        const double maxHoldingSeconds = 5.0;
        var strategy = CreateStrategy(
            entryThreshold: 1.0,
            exitThreshold: 0.0,
            warmupTicks: 0,
            maxHoldingSeconds: maxHoldingSeconds);

        var time = StartTime;
        for (var i = 0; i < spikeStep; i++)
        {
            _ = strategy.ProcessBook(CreateBook(time, AssetX, 100.0, 100.0));
            _ = strategy.ProcessBook(CreateBook(time, AssetY, 150.0, 150.0));
            time = time.AddSeconds(1);
        }

        _ = strategy.ProcessBook(CreateBook(time, AssetX, 100.0, 100.0));
        var entry = strategy.ProcessBook(CreateBook(time, AssetY, 156.0, 156.0));
        Assert.That(entry, Is.Not.Null);

        // Fewer pieces were actually executed than the signal requested.
        strategy.ReconcilePosition(xQty: 3, yQty: -2);

        // Act: wait for the time stop to trigger
        PairTradingSignal? exit = null;
        for (var i = 1; i <= (int)maxHoldingSeconds; i++)
        {
            time = time.AddSeconds(1);
            _ = strategy.ProcessBook(CreateBook(time, AssetX, 100.0, 100.0));
            exit = strategy.ProcessBook(CreateBook(time, AssetY, 150.0, 150.0));
        }

        // Assert
        Assert.That(exit, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(exit!.XQtyLots, Is.EqualTo(-3));
            Assert.That(exit.YQtyLots, Is.EqualTo(2));
            Assert.That(strategy.HasOpenPosition, Is.False);
        });
    }

    [Test]
    public void ReconcilePosition_ConvertsPiecesToLots()
    {
        // Arrange: the portfolio reports pieces, while signals are sized in lots.
        const int spikeStep = 200;
        const double maxHoldingSeconds = 5.0;
        var strategy = CreateStrategy(
            entryThreshold: 1.0,
            exitThreshold: 0.0,
            lotSizeX: 10,
            lotSizeY: 100,
            warmupTicks: 0,
            maxHoldingSeconds: maxHoldingSeconds);

        var time = StartTime;
        for (var i = 0; i < spikeStep; i++)
        {
            _ = strategy.ProcessBook(CreateBook(time, AssetX, 100.0, 100.0));
            _ = strategy.ProcessBook(CreateBook(time, AssetY, 150.0, 150.0));
            time = time.AddSeconds(1);
        }

        _ = strategy.ProcessBook(CreateBook(time, AssetX, 100.0, 100.0));
        Assert.That(strategy.ProcessBook(CreateBook(time, AssetY, 156.0, 156.0)), Is.Not.Null);

        // 30 pieces of X and -200 pieces of Y equal 3 and -2 lots.
        strategy.ReconcilePosition(xQty: 30m, yQty: -200m);

        // Act: wait for the time stop to trigger.
        PairTradingSignal? exit = null;
        for (var i = 1; i <= (int)maxHoldingSeconds; i++)
        {
            time = time.AddSeconds(1);
            _ = strategy.ProcessBook(CreateBook(time, AssetX, 100.0, 100.0));
            exit = strategy.ProcessBook(CreateBook(time, AssetY, 150.0, 150.0));
        }

        // Assert
        Assert.That(exit, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(exit!.XQtyLots, Is.EqualTo(-3));
            Assert.That(exit.YQtyLots, Is.EqualTo(2));
            Assert.That(strategy.HasOpenPosition, Is.False);
        });
    }

    [Test]
    public void FeeGuard_BlocksEntryWhenProfitDoesNotCoverFees()
    {
        // Arrange
        var prices = new List<(double X, double Y)>();
        for (var i = 0; i < 400; i++)
        {
            prices.Add((100.0, i == 200 ? 156.0 : 150.0));
        }

        var withoutFees = Run(
            CreateStrategy(entryThreshold: 1.0, exitThreshold: 0.3, warmupTicks: 0),
            prices);

        var withFees = Run(
            CreateStrategy(
                entryThreshold: 1.0,
                exitThreshold: 0.3,
                warmupTicks: 0,
                feeRateX: 0.05,
                feeRateY: 0.05),
            prices);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(withoutFees, Is.Not.Empty);
            Assert.That(withFees, Is.Empty);
        });
    }

    [Test]
    public void InvalidMidPrice_IsIgnoredWithoutPoisoningFilter()
    {
        // Arrange
        var strategy = CreateStrategy(entryThreshold: 1.0, exitThreshold: 0.3, warmupTicks: 0);
        var time = StartTime;

        for (var i = 0; i < 100; i++)
        {
            _ = strategy.ProcessBook(CreateBook(time, AssetX, 100.0, 100.0));
            _ = strategy.ProcessBook(CreateBook(time, AssetY, 150.0, 150.0));
            time = time.AddSeconds(1);
        }

        var nanBookY = new OrderBookDepth(
            time,
            AssetY,
            [new OrderBookLevel(double.NaN, 1)],
            [new OrderBookLevel(double.NaN, 1)]);

        // Act
        var nanSignal = strategy.ProcessBook(nanBookY);
        time = time.AddSeconds(1);

        var bookX = CreateBook(time, AssetX, 100.0, 100.0);
        var bookY = CreateBook(time, AssetY, 156.0, 156.0);
        _ = strategy.ProcessBook(bookX);
        var spikeSignal = strategy.ProcessBook(bookY);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(nanSignal, Is.Null);
            Assert.That(spikeSignal, Is.Not.Null, "A NaN price must not break the filter state");
        });
    }

    [Test]
    public void StationaryRegime_WhenZScoreIsBelowThreshold_DoesNotEnter()
    {
        // Arrange
        var data = SyntheticMarketDataGenerator.GenerateStationaryPair(
            steps: 500,
            trueBeta: 1.5,
            trueAlpha: 10.0,
            noiseStdDev: 1.0);

        var strategy = CreateStrategy(entryThreshold: 10.0, exitThreshold: 0.01);

        // Act
        var traces = Run(strategy, ToPrices(data));

        // Assert: the 10-sigma threshold is unreachable on a cointegrated pair
        Assert.Multiple(() =>
        {
            Assert.That(traces, Is.Empty);
            Assert.That(strategy.HasOpenPosition, Is.False);
        });
    }

    [Test]
    public void StationaryRegime_EntriesRespectThresholdDirectionAndLotBounds()
    {
        // Arrange
        const double entryThreshold = 0.5;
        const double exitThreshold = 0.1;
        const int maxLots = 5;

        var data = SyntheticMarketDataGenerator.GenerateStationaryPair(
            steps: 800,
            trueBeta: 1.5,
            trueAlpha: 10.0,
            noiseStdDev: 1.0);

        var strategy = CreateStrategy(entryThreshold, exitThreshold, maxLots);

        // Act
        var traces = Run(strategy, ToPrices(data));

        // Assert
        Assert.That(traces, Is.Not.Empty, "Trades were expected on a cointegrated pair with a low threshold");
        var (openX, openY) = AssertSignalInvariants(traces, entryThreshold, exitThreshold, maxLots);
        Assert.That(strategy.HasOpenPosition, Is.EqualTo(openX != 0 || openY != 0));
    }

    [Test]
    public void OpenPosition_IsNotDoubledWhileExitThresholdIsNotReached()
    {
        // Arrange: exit = 1e-9 makes the exit practically unreachable
        const double entryThreshold = 0.8;
        const double exitThreshold = 1e-9;
        const int maxLots = 5;

        var data = SyntheticMarketDataGenerator.GenerateStationaryPair(
            steps: 800,
            trueBeta: 1.5,
            trueAlpha: 10.0,
            noiseStdDev: 1.0);

        var strategy = CreateStrategy(entryThreshold, exitThreshold, maxLots);

        // Act
        var traces = Run(strategy, ToPrices(data));

        // Assert: while a position is open, repeated entries are impossible
        Assert.That(traces, Has.Count.EqualTo(1), "Exactly one entry without position averaging was expected");
        var entry = traces[0].Signal;
        Assert.Multiple(() =>
        {
            Assert.That(Math.Abs(entry.Params[SignalParamKeys.ZScore]), Is.GreaterThan(entryThreshold));
            Assert.That(entry.XQtyLots, Is.Not.Zero);
            Assert.That(entry.YQtyLots, Is.Not.Zero);
            Assert.That(strategy.HasOpenPosition, Is.True);
        });
    }

    [Test]
    public void OutlierSpike_OpensAndThenClosesPositionWithOppositeLots()
    {
        // Arrange: a deterministic synthetic series without noise,
        // so that entry and exit happen strictly on the spike.
        const int spikeStep = 200;
        const double entryThreshold = 1.0;
        const double exitThreshold = 0.3;

        var prices = new List<(double X, double Y)>();
        for (var i = 0; i < 400; i++)
        {
            prices.Add((100.0, i == spikeStep ? 156.0 : 150.0));
        }

        var strategy = CreateStrategy(entryThreshold, exitThreshold);

        // Act
        var traces = Run(strategy, prices);

        // Assert
        Assert.That(traces, Has.Count.EqualTo(2), "Exactly one spike entry and the subsequent exit were expected");
        var entry = traces[0].Signal;
        var exit = traces[1].Signal;

        Assert.Multiple(() =>
        {
            Assert.That(traces[0].Tick, Is.EqualTo(spikeStep));
            Assert.That(entry.Params[SignalParamKeys.ZScore], Is.GreaterThan(entryThreshold));
            Assert.That(entry.XQtyLots, Is.GreaterThan(0), "Y is expensive — Long X was expected");
            Assert.That(entry.YQtyLots, Is.LessThan(0), "Y is expensive — Short Y was expected");

            Assert.That(Math.Abs(exit.Params[SignalParamKeys.ZScore]), Is.LessThan(exitThreshold));
            Assert.That(exit.XQtyLots, Is.EqualTo(-entry.XQtyLots));
            Assert.That(exit.YQtyLots, Is.EqualTo(-entry.YQtyLots));

            Assert.That(strategy.HasOpenPosition, Is.False);
        });
    }

    [Test]
    public void RegimeShift_KeepsProducingValidSignalsInBothRegimes()
    {
        // Arrange
        const int shiftStep = 500;
        const double entryThreshold = 1.0;
        const double exitThreshold = 0.3;
        const int maxLots = 5;

        var data = SyntheticMarketDataGenerator.GenerateRegimeShiftPair(
            steps: 1200,
            shiftStep: shiftStep,
            beta1: 1.2, alpha1: 5.0,
            beta2: 2.0, alpha2: -15.0,
            noiseStdDev: 1.0);

        var strategy = CreateStrategy(entryThreshold, exitThreshold, maxLots);

        // Act
        var traces = Run(strategy, ToPrices(data));

        // Assert
        Assert.That(traces, Is.Not.Empty);
        Assert.That(traces.Any(t => t.Tick < shiftStep), Is.True,
            "There were no trades before the regime change");
        Assert.That(traces.Any(t => t.Tick >= shiftStep), Is.True,
            "The strategy stopped trading after the regime change");

        _ = AssertSignalInvariants(traces, entryThreshold, exitThreshold, maxLots);
    }

    [Test]
    public void DriftingBeta_ProducesBoundedFiniteSignals()
    {
        // Arrange
        const double entryThreshold = 1.0;
        const double exitThreshold = 0.3;
        const int maxLots = 5;

        var data = SyntheticMarketDataGenerator.GenerateDriftingBetaPair(
            steps: 1000,
            startBeta: 1.0,
            endBeta: 2.5,
            trueAlpha: 5.0,
            noiseStdDev: 0.8);

        var strategy = CreateStrategy(entryThreshold, exitThreshold, maxLots);

        // Act
        var traces = Run(strategy, ToPrices(data));

        // Assert: beta drift must not break numerical stability or lot sizes
        Assert.That(traces, Is.Not.Empty);
        _ = AssertSignalInvariants(traces, entryThreshold, exitThreshold, maxLots);
    }

    [Test]
    public void DivergingPair_KeepsSignalsWellFormed()
    {
        // Arrange
        const int divergeStep = 100;
        const double entryThreshold = 0.5;
        const double exitThreshold = 0.1;
        const int maxLots = 10;

        var data = SyntheticMarketDataGenerator.GenerateDivergingPair(
            steps: 400,
            divergeStep: divergeStep,
            trueBeta: 1.5,
            trueAlpha: 0.0);

        var strategy = CreateStrategy(entryThreshold, exitThreshold, maxLots);

        // Act
        var traces = Run(strategy, ToPrices(data));

        // Assert: even when cointegration breaks down, signals remain valid
        Assert.That(traces, Is.Not.Empty);
        Assert.That(traces.Any(t => t.Tick >= divergeStep), Is.True,
            "The strategy stopped generating signals after cointegration broke down");
        _ = AssertSignalInvariants(traces, entryThreshold, exitThreshold, maxLots);
    }

    [Test]
    public void PriceRatio_ScalesFilteredPriceXButNotTheOrderBook()
    {
        // Arrange
        const double priceRatio = 2.0;
        var strategy = CreateStrategy(entryThreshold: 2.0, exitThreshold: 0.5, priceRatio: priceRatio);

        var prices = new List<(double X, double Y)>();
        for (var i = 0; i < 120; i++)
        {
            prices.Add((100.0, 200.0));
        }

        // A sharp X shift: in the filter's scale this is 300 versus Y = 200
        prices.Add((150.0, 200.0));

        // Act
        var traces = Run(strategy, prices);

        // Assert
        Assert.That(traces, Is.Not.Empty, "The X shift should have produced an entry");
        var signal = traces[0].Signal;
        Assert.Multiple(() =>
        {
            Assert.That(signal.Params[SignalParamKeys.PriceX], Is.EqualTo(150.0 * priceRatio).Within(1e-9));
            Assert.That(signal.Params[SignalParamKeys.PriceY], Is.EqualTo(200.0).Within(1e-9));
            Assert.That(signal.BookX.MidPrice, Is.EqualTo(150.0).Within(1e-9));
            Assert.That(signal.BookY.MidPrice, Is.EqualTo(200.0).Within(1e-9));
        });
    }

    [Test]
    public void LongRunStationaryData_DoesNotProduceNaNAndKeepsSizesBounded()
    {
        // Arrange
        const double entryThreshold = 0.5;
        const double exitThreshold = 0.1;
        const int maxLots = 10;

        var data = SyntheticMarketDataGenerator.GenerateStationaryPair(
            steps: 3000,
            trueBeta: 1.5,
            trueAlpha: 10.0,
            noiseStdDev: 1.0);

        var strategy = CreateStrategy(entryThreshold, exitThreshold, maxLots);

        // Act
        var traces = Run(strategy, ToPrices(data));

        // Assert
        Assert.That(traces, Is.Not.Empty);
        _ = AssertSignalInvariants(traces, entryThreshold, exitThreshold, maxLots);
    }

    private static KalmanFilterBasicStrategy CreateStrategy(
        double entryThreshold = 2.0,
        double exitThreshold = 0.5,
        int maxLots = 10,
        int lotSizeX = 1,
        int lotSizeY = 1,
        double priceRatio = 1.0,
        double delta = 1e-4,
        double obsNoise = 1.0,
        int warmupTicks = 50,
        double maxHoldingSeconds = 0.0,
        double maxAbsZScore = 0.0,
        double feeRateX = 0.0,
        double feeRateY = 0.0)
    {
        var metadata = new AlgoMetadata
        {
            AssetX = AssetX,
            AssetY = AssetY,
            StrategyId = Guid.NewGuid(),
            AlgoType = nameof(KalmanFilterBasicStrategy),
            AlgoParams = new Dictionary<string, double>
            {
                [AlgoMetadata.Keys.EntryThreshold] = entryThreshold,
                [AlgoMetadata.Keys.ExitThreshold] = exitThreshold,
                [AlgoMetadata.Keys.MaxLots] = maxLots,
                [AlgoMetadata.Keys.LotSizeX] = lotSizeX,
                [AlgoMetadata.Keys.LotSizeY] = lotSizeY,
                [AlgoMetadata.Keys.PriceRatio] = priceRatio,
                [AlgoMetadata.Keys.Delta] = delta,
                [AlgoMetadata.Keys.ObsNoise] = obsNoise,
                [AlgoMetadata.Keys.WarmupTicks] = warmupTicks,
                [AlgoMetadata.Keys.MaxHoldingSeconds] = maxHoldingSeconds,
                [AlgoMetadata.Keys.MaxAbsZScore] = maxAbsZScore,
                [AlgoMetadata.Keys.FeeRateX] = feeRateX,
                [AlgoMetadata.Keys.FeeRateY] = feeRateY,
            },
        };

        return new KalmanFilterBasicStrategy(metadata);
    }

    private static List<(double X, double Y)> ToPrices(
        IEnumerable<SyntheticMarketDataGenerator.PriceTick> data)
        => [.. data.Select(tick => (tick.X, tick.Y))];

    private static List<SignalTrace> Run(
        KalmanFilterBasicStrategy strategy,
        IEnumerable<(double X, double Y)> prices)
    {
        var traces = new List<SignalTrace>();
        var tick = 0;

        foreach (var (priceX, priceY) in prices)
        {
            var timestamp = StartTime.AddSeconds(tick);
            var bookX = CreateBook(timestamp, AssetX, priceX, priceX);
            var bookY = CreateBook(timestamp, AssetY, priceY, priceY);

            // The strategy processes both books independently, so one pair
            // can produce two filter updates and two signals.
            var signalX = strategy.ProcessBook(bookX);
            if (signalX is not null)
            {
                traces.Add(new SignalTrace(tick, signalX));
            }

            var signalY = strategy.ProcessBook(bookY);
            if (signalY is not null)
            {
                traces.Add(new SignalTrace(tick, signalY));
            }

            tick++;
        }

        return traces;
    }

    private static OrderBookDepth CreateBook(DateTime timestamp, ushort assetId, double bid, double ask)
        => OrderBookStub.Create(timestamp, assetId, bid, ask);

    /// <summary>
    /// Verifies the invariants of the signal sequence and returns the accumulated
    /// open position. The entry direction is fixed by the current implementation:
    /// ZScore &gt; 0 =&gt; Long X / Short Y, ZScore &lt; 0 =&gt; Short X / Long Y.
    /// </summary>
    private static (int OpenX, int OpenY) AssertSignalInvariants(
        IReadOnlyList<SignalTrace> traces,
        double entryThreshold,
        double exitThreshold,
        int maxLots)
    {
        var openX = 0;
        var openY = 0;

        foreach (var trace in traces)
        {
            var signal = trace.Signal;
            var zScore = signal.Params[SignalParamKeys.ZScore];
            var beta = signal.Params[SignalParamKeys.Beta];

            Assert.Multiple(() =>
            {
                Assert.That(double.IsFinite(zScore), Is.True, $"Tick {trace.Tick}: ZScore={zScore}");
                Assert.That(double.IsFinite(beta), Is.True, $"Tick {trace.Tick}: Beta={beta}");
                Assert.That(Math.Abs(signal.XQtyLots), Is.LessThanOrEqualTo(maxLots),
                    $"Tick {trace.Tick}: XQtyLots={signal.XQtyLots}");
                Assert.That(Math.Abs(signal.YQtyLots), Is.LessThanOrEqualTo(maxLots),
                    $"Tick {trace.Tick}: YQtyLots={signal.YQtyLots}");
            });

            if (openX == 0 && openY == 0)
            {
                // Entry: the signal must be beyond the threshold, and the direction follows the sign of Z
                Assert.Multiple(() =>
                {
                    Assert.That(Math.Abs(zScore), Is.GreaterThan(entryThreshold),
                        $"Tick {trace.Tick}: entry at ZScore={zScore}");
                    Assert.That(signal.XQtyLots, Is.Not.Zero);
                    Assert.That(signal.YQtyLots, Is.Not.Zero);
                    Assert.That(Math.Sign(signal.XQtyLots), Is.EqualTo(Math.Sign(zScore)),
                        $"Tick {trace.Tick}: XQtyLots={signal.XQtyLots}, ZScore={zScore}");
                    Assert.That(Math.Sign(signal.YQtyLots), Is.EqualTo(-Math.Sign(zScore)),
                        $"Tick {trace.Tick}: YQtyLots={signal.YQtyLots}, ZScore={zScore}");
                });
            }
            else
            {
                // Exit: only when Z returns to the corridor and with exactly the opposite volume
                Assert.Multiple(() =>
                {
                    Assert.That(Math.Abs(zScore), Is.LessThan(exitThreshold),
                        $"Tick {trace.Tick}: exit at ZScore={zScore}, openX={openX}, openY={openY}");
                    Assert.That(signal.XQtyLots, Is.EqualTo(-openX));
                    Assert.That(signal.YQtyLots, Is.EqualTo(-openY));
                });
            }

            openX += signal.XQtyLots;
            openY += signal.YQtyLots;
        }

        return (openX, openY);
    }
}
