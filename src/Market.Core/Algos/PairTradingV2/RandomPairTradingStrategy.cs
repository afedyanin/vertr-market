using Market.Core.Algos.Common;
using Market.Core.Models;
using Market.Core.Repositories;

namespace Market.Core.Algos.PairTradingV2;

public class RandomPairTradingStrategy : PairTradingAlgoBase
{
    private readonly object _sync = new();
    private readonly Random _random;

    private readonly double _entryIntensityPerMinute;
    private readonly double _exitIntensityPerMinute;
    private readonly double _maxHoldingSeconds;
    private readonly double _beta;
    private readonly int _maxLots;

    private DateTime _lastProcessedTimestamp = DateTime.MinValue;
    private DateTime? _entryTimestamp;

    public RandomPairTradingStrategy(AlgoMetadata metadata, IStaticDataProvider staticDataProvider)
        : base(metadata, staticDataProvider)
    {
        _entryIntensityPerMinute = metadata.GetDouble(AlgoMetadata.Keys.EntryIntensityPerMinute, 1.0);
        _exitIntensityPerMinute = metadata.GetDouble(AlgoMetadata.Keys.ExitIntensityPerMinute, 1.0);
        _maxHoldingSeconds = metadata.GetDouble(AlgoMetadata.Keys.MaxHoldingSeconds, 0.0);
        _beta = metadata.GetDouble(AlgoMetadata.Keys.InitialBeta, 1.0);
        _maxLots = metadata.GetInt(AlgoMetadata.Keys.MaxLots, 1, min: 1);
        _random = new Random(metadata.GetOptionalInt(AlgoMetadata.Keys.RandomSeed) ?? DeriveSeed(StrategyId));

        ValidateParams(metadata);
    }

    public override PairTradingSignal? ProcessBook(OrderBookDepth book)
    {
        lock (_sync)
        {
            return base.ProcessBook(book);
        }
    }

    // Signals are generated only on the Y event so that a single pair of books
    // does not produce two independent decisions.
    protected override PairTradingSignal? ProcessTickX() => null;

    protected override PairTradingSignal? ProcessTickY() => ProcessTick();

    private PairTradingSignal? ProcessTick()
    {
        if (_lastDepthX is null || _lastDepthY is null)
        {
            return null;
        }

        var timestamp = _lastDepthY.Timestamp;

        // Guard against re-processing the same Y book.
        if (timestamp <= _lastProcessedTimestamp)
        {
            return null;
        }

        var elapsedSeconds = _lastProcessedTimestamp == DateTime.MinValue
            ? 0.0
            : Math.Max(0.0, (timestamp - _lastProcessedTimestamp).TotalSeconds);

        _lastProcessedTimestamp = timestamp;

        if (HasOpenPosition)
        {
            return ProcessExit(timestamp, elapsedSeconds);
        }

        return ProcessEntry(timestamp, elapsedSeconds);
    }

    private PairTradingSignal? ProcessEntry(DateTime timestamp, double elapsedSeconds)
    {
        if (!ShouldFire(_entryIntensityPerMinute, elapsedSeconds))
        {
            return null;
        }

        (var lotsX, var lotsY) = ApproximateLotCalculator.CalculateLots(
            _beta,
            AssetX.LotSize,
            AssetY.LotSize,
            _maxLots);

        if (lotsX <= 0 || lotsY <= 0)
        {
            return null;
        }

        var isLongX = _random.Next(2) == 0;
        var xQty = isLongX ? lotsX : -lotsX;
        var yQty = isLongX ? -lotsY : lotsY;

        var signal = CreateSignal(timestamp, xQty, yQty);
        TrackPosition(xQty, yQty, timestamp);

        return signal;
    }

    private PairTradingSignal? ProcessExit(DateTime timestamp, double elapsedSeconds)
    {
        var timedOut = _maxHoldingSeconds > 0.0
            && _entryTimestamp is not null
            && (timestamp - _entryTimestamp.Value).TotalSeconds >= _maxHoldingSeconds;

        if (!timedOut && !ShouldFire(_exitIntensityPerMinute, elapsedSeconds))
        {
            return null;
        }

        // Close exactly what is actually open: after partial fills
        // the volumes may differ from the original intent.
        var xQty = -_openXQtyLots;
        var yQty = -_openYQtyLots;

        var signal = CreateSignal(timestamp, xQty, yQty);
        TrackPosition(xQty, yQty, timestamp);

        return signal;
    }

    private PairTradingSignal CreateSignal(DateTime timestamp, int xQtyLots, int yQtyLots)
        => new()
        {
            StrategyId = StrategyId,
            BookX = _lastDepthX!,
            BookY = _lastDepthY!,
            XQtyLots = xQtyLots,
            YQtyLots = yQtyLots,
        };

    private void TrackPosition(int xQtyLots, int yQtyLots, DateTime timestamp)
    {
        var wasFlat = !HasOpenPosition;

        _openXQtyLots += xQtyLots;
        _openYQtyLots += yQtyLots;

        if (wasFlat && HasOpenPosition)
        {
            _entryTimestamp = timestamp;
        }
        else if (!HasOpenPosition)
        {
            _entryTimestamp = null;
        }
    }

    private bool ShouldFire(double intensityPerMinute, double elapsedSeconds)
    {
        if (intensityPerMinute <= 0.0 || elapsedSeconds <= 0.0 || !double.IsFinite(elapsedSeconds))
        {
            return false;
        }

        var probability = 1.0 - Math.Exp(-intensityPerMinute * elapsedSeconds / 60.0);

        return probability >= 1.0 || _random.NextDouble() < probability;
    }

    private static int DeriveSeed(Guid strategyId)
        => BitConverter.ToInt32(strategyId.ToByteArray(), 0);

    private void ValidateParams(AlgoMetadata metadata)
    {
        if (_entryIntensityPerMinute < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(metadata), _entryIntensityPerMinute,
                $"{AlgoMetadata.Keys.EntryIntensityPerMinute} must be non-negative.");
        }

        if (_exitIntensityPerMinute < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(metadata), _exitIntensityPerMinute,
                $"{AlgoMetadata.Keys.ExitIntensityPerMinute} must be non-negative.");
        }

        if (_maxHoldingSeconds < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(metadata), _maxHoldingSeconds,
                $"{AlgoMetadata.Keys.MaxHoldingSeconds} must be non-negative.");
        }

        if (_beta <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(metadata), _beta,
                $"{AlgoMetadata.Keys.InitialBeta} must be positive.");
        }
    }
}
