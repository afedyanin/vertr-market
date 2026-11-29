using Market.Core.Algos.Common;
using Market.Core.Models;
using Market.Core.Repositories;

namespace Market.Core.Algos.PairTradingV2;

/// <summary>
/// Random pair strategy: at a given intensity it opens market
/// pairs (Long X / Short Y or Short X / Long Y) and closes them
/// at random.
/// </summary>
/// <remarks>
/// <para>
/// An event is a new book on <see cref="PairTradingAlgoBase.AssetY"/>:
/// the X book is only remembered, so a single pair of books is not processed
/// twice. This is the same principle as in
/// <see cref="KalmanFilterBasicStrategy"/>.
/// </para>
/// <para>
/// The intensity is specified in events per minute and does not depend on the stream rate:
/// the probability of firing over an interval <c>dt</c> is computed as
/// <c>1 - exp(-intensity * dt / 60)</c> (Poisson process). Therefore
/// the strategy behaves the same way on data with different update frequencies.
/// </para>
/// <para>
/// <c>AlgoParams</c> parameters:
/// <list type="bullet">
/// <item><c>EntryIntensityPerMinute</c> — average number of pair entries per minute
/// (default <c>1</c>; <c>0</c> disables entries).</item>
/// <item><c>ExitIntensityPerMinute</c> — average number of random exits per
/// minute (default <c>1</c>; <c>0</c> disables random exits).</item>
/// <item><c>MaxHoldingSeconds</c> — forced close by time
/// (<c>0</c> — disabled).</item>
/// <item><c>InitialBeta</c>, <c>MaxLots</c> — leg size ratio and limit.
/// Lot sizes are resolved from <see cref="IStaticDataProvider"/>.</item>
/// <item><c>RandomSeed</c> — random number generator seed for
/// reproducible runs. If not specified, it is derived from
/// <c>StrategyId</c>.</item>
/// </list>
/// </para>
/// </remarks>
public class RandomPairTradingStrategy : PairTradingAlgoBase, IPositionReconcilable
{
    private readonly object _sync = new();
    private readonly Random _random;

    private readonly double _entryIntensityPerMinute;
    private readonly double _exitIntensityPerMinute;
    private readonly double _maxHoldingSeconds;
    private readonly double _beta;
    private readonly int _lotSizeX;
    private readonly int _lotSizeY;
    private readonly int _maxLots;

    private DateTime _lastProcessedTimestamp = DateTime.MinValue;
    private DateTime? _entryTimestamp;

    public RandomPairTradingStrategy(AlgoMetadata metadata, IStaticDataProvider staticDataProvider)
        : base(metadata)
    {
        ArgumentNullException.ThrowIfNull(staticDataProvider);

        _lotSizeX = staticDataProvider.GetLotSize(metadata.AssetX);
        _lotSizeY = staticDataProvider.GetLotSize(metadata.AssetY);

        _entryIntensityPerMinute = GetDouble(AlgoMetadata.Keys.EntryIntensityPerMinute, 1.0);
        _exitIntensityPerMinute = GetDouble(AlgoMetadata.Keys.ExitIntensityPerMinute, 1.0);
        _maxHoldingSeconds = GetDouble(AlgoMetadata.Keys.MaxHoldingSeconds, 0.0);
        _beta = GetDouble(AlgoMetadata.Keys.InitialBeta, 1.0);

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

        _maxLots = GetInt(AlgoMetadata.Keys.MaxLots, 1, min: 1);

        _random = new Random(GetOptionalInt(AlgoMetadata.Keys.RandomSeed) ?? DeriveSeed(StrategyId));
    }

    public override PairTradingSignal? ProcessBook(OrderBookDepth book)
    {
        lock (_sync)
        {
            return base.ProcessBook(book);
        }
    }

    /// <summary>
    /// Reconciles the internal position with the actual portfolio position.
    /// </summary>
    /// <param name="xQty">Actual position in asset X, in pieces.</param>
    /// <param name="yQty">Actual position in asset Y, in pieces.</param>
    public void ReconcilePosition(decimal xQty, decimal yQty)
    {
        lock (_sync)
        {
            _openXQtyLots = ToLots(xQty / _lotSizeX);
            _openYQtyLots = ToLots(yQty / _lotSizeY);

            if (!HasOpenPosition)
            {
                _entryTimestamp = null;
            }
        }
    }

    private static int ToLots(decimal quantity)
        => decimal.ToInt32(decimal.Round(quantity, 0, MidpointRounding.ToZero));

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
            _lotSizeX,
            _lotSizeY,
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

    private double GetDouble(string key, double defaultValue)
    {
        var value = AlgoParams.GetValueOrDefault(key, defaultValue);

        if (!double.IsFinite(value) || value < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(key), value,
                $"Parameter '{key}' must be a finite non-negative number.");
        }

        return value;
    }

    private int GetInt(string key, int defaultValue, int min)
    {
        var raw = AlgoParams.GetValueOrDefault(key, defaultValue);

        if (!double.IsFinite(raw) || raw != Math.Truncate(raw)
            || raw < int.MinValue || raw > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(key), raw,
                $"Parameter '{key}' must be an integer.");
        }

        var value = (int)raw;

        if (value < min)
        {
            throw new ArgumentOutOfRangeException(nameof(key), value,
                $"Parameter '{key}' must be >= {min}.");
        }

        return value;
    }

    private int? GetOptionalInt(string key)
    {
        if (!AlgoParams.TryGetValue(key, out var raw))
        {
            return null;
        }

        if (!double.IsFinite(raw) || raw != Math.Truncate(raw)
            || raw < int.MinValue || raw > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(key), raw,
                $"Parameter '{key}' must be an integer.");
        }

        return (int)raw;
    }
}
