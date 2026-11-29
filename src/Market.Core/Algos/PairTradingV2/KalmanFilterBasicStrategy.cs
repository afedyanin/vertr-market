using Market.Core.Algos.Common;
using Market.Core.Models;
using Market.Core.Repositories;

namespace Market.Core.Algos.PairTradingV2;

/// <summary>
/// Basic Kalman filter pair trading strategy.
///
/// Model: <c>PriceY = Beta * PriceX + Alpha</c>. The filter is updated only
/// on the Y event (the dependent leg); X is used as the last known price.
/// This prevents the filter from being updated twice for the same pair of books.
/// </summary>
public class KalmanFilterBasicStrategy : PairTradingAlgoBase, IPositionReconcilable
{
    private readonly object _sync = new();
    private readonly PairsKalmanFilter _kalmanFilter;

    private readonly double _entryThreshold;
    private readonly double _exitThreshold;
    private readonly int _lotSizeX;
    private readonly int _lotSizeY;
    private readonly int _maxLots;
    private readonly double _priceRatio;
    private readonly int _warmupTicks;
    private readonly double _maxHoldingSeconds;
    private readonly double _maxAbsZScore;
    private readonly double _feeRateX;
    private readonly double _feeRateY;

    private DateTime _lastProcessedTimestamp = DateTime.MinValue;
    private int _processedTicks;
    private DateTime? _entryTimestamp;

    public KalmanFilterBasicStrategy(AlgoMetadata metadata, IStaticDataProvider staticDataProvider)
        : base(metadata)
    {
        ArgumentNullException.ThrowIfNull(staticDataProvider);

        _lotSizeX = staticDataProvider.GetLotSize(metadata.AssetX);
        _lotSizeY = staticDataProvider.GetLotSize(metadata.AssetY);

        var delta = GetDouble(AlgoMetadata.Keys.Delta, 1e-4);
        if (delta <= 0.0 || delta >= 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(metadata), delta,
                $"{AlgoMetadata.Keys.Delta} must be in the (0, 1) interval.");
        }

        var obsNoise = GetDouble(AlgoMetadata.Keys.ObsNoise, 1.0);
        if (obsNoise <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(metadata), obsNoise,
                $"{AlgoMetadata.Keys.ObsNoise} must be positive.");
        }

        _kalmanFilter = new PairsKalmanFilter(delta, obsNoise);

        _priceRatio = GetDouble(AlgoMetadata.Keys.PriceRatio, 1.0);
        _maxLots = GetInt(AlgoMetadata.Keys.MaxLots, 10, min: 1);
        _entryThreshold = GetDouble(AlgoMetadata.Keys.EntryThreshold, 2.0);
        _exitThreshold = GetDouble(AlgoMetadata.Keys.ExitThreshold, 0.5);
        _warmupTicks = GetInt(AlgoMetadata.Keys.WarmupTicks, 50, min: 0);
        _maxHoldingSeconds = GetDouble(AlgoMetadata.Keys.MaxHoldingSeconds, 0.0);
        _maxAbsZScore = GetDouble(AlgoMetadata.Keys.MaxAbsZScore, 0.0);
        _feeRateX = GetDouble(AlgoMetadata.Keys.FeeRateX, 0.0);
        _feeRateY = GetDouble(AlgoMetadata.Keys.FeeRateY, 0.0);

        if (_priceRatio <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(metadata), _priceRatio,
                $"{AlgoMetadata.Keys.PriceRatio} must be positive.");
        }

        if (_entryThreshold <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(metadata), _entryThreshold,
                $"{AlgoMetadata.Keys.EntryThreshold} must be positive.");
        }

        if (_exitThreshold < 0.0 || _exitThreshold >= _entryThreshold)
        {
            throw new ArgumentOutOfRangeException(nameof(metadata), _exitThreshold,
                $"{AlgoMetadata.Keys.ExitThreshold} must be non-negative and less than the entry threshold.");
        }

        if (_maxHoldingSeconds < 0.0 || _maxAbsZScore < 0.0 || _feeRateX < 0.0 || _feeRateY < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(metadata), "Time stop, Z-stop and fee rates must be non-negative.");
        }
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
    /// Call it after orders are filled/rejected so that the exit is sized
    /// from the real volume rather than from the strategy's intent.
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

    // X is only remembered in the base class. The filter is updated on Y,
    // so a single pair of books is not processed twice.
    protected override PairTradingSignal? ProcessTickX() => null;

    protected override PairTradingSignal? ProcessTickY() => ProcessTick();

    private PairTradingSignal? ProcessTick()
    {
        // No calculation is possible until data for both instruments has been received.
        if (_lastDepthX is null || _lastDepthY is null)
        {
            return null;
        }

        // Guard against re-processing the same Y event.
        if (_lastDepthY.Timestamp <= _lastProcessedTimestamp)
        {
            return null;
        }

        var rawPriceX = _lastDepthX.MidPrice;
        var rawPriceY = _lastDepthY.MidPrice;

        // OrderBookDepth.IsValid only checks that the sides are present, but not
        // that the prices are finite and positive.
        if (rawPriceX is not > 0 || !double.IsFinite(rawPriceX.Value))
        {
            return null;
        }

        if (rawPriceY is not > 0 || !double.IsFinite(rawPriceY.Value))
        {
            return null;
        }

        var priceX = rawPriceX.Value * _priceRatio;
        var priceY = rawPriceY.Value;

        if (!double.IsFinite(priceX))
        {
            return null;
        }

        _lastProcessedTimestamp = _lastDepthY.Timestamp;

        // Model: PriceY = Beta * PriceX + Alpha
        var stepResult = _kalmanFilter.Update(priceY, priceX);
        _processedTicks++;

        if (!IsFinite(stepResult))
        {
            // Numerical instability: reset the filter and skip the tick.
            _kalmanFilter.Reset();
            return null;
        }

        if (_processedTicks <= _warmupTicks)
        {
            return null;
        }

        var timestamp = _lastDepthY.Timestamp > _lastDepthX.Timestamp
            ? _lastDepthY.Timestamp
            : _lastDepthX.Timestamp;

        (var xQty, var yQty) = GetQty(stepResult, rawPriceX.Value, priceY, timestamp);

        if (xQty == 0 && yQty == 0)
        {
            return null;
        }

        var wasFlat = !HasOpenPosition;

        var signal = new PairTradingSignal
        {
            StrategyId = StrategyId,
            BookX = _lastDepthX,
            BookY = _lastDepthY,
            XQtyLots = xQty,
            YQtyLots = yQty,
        };

        signal.Params[SignalParamKeys.PriceX] = priceX;
        signal.Params[SignalParamKeys.PriceY] = priceY;
        signal.Params[SignalParamKeys.Alpha] = stepResult.Alpha;
        signal.Params[SignalParamKeys.Beta] = stepResult.Beta;
        signal.Params[SignalParamKeys.Spread] = stepResult.Spread;
        signal.Params[SignalParamKeys.ZScore] = stepResult.ZScore;

        _openXQtyLots += xQty;
        _openYQtyLots += yQty;

        if (wasFlat && HasOpenPosition)
        {
            _entryTimestamp = timestamp;
        }
        else if (!HasOpenPosition)
        {
            _entryTimestamp = null;
        }

        return signal;
    }

    private (int xQty, int yQty) GetQty(
        PairsKalmanFilter.StepResult stepResult,
        double feePriceX,
        double feePriceY,
        DateTime timestamp)
    {
        var zScore = stepResult.ZScore;
        var absZScore = Math.Abs(zScore);

        if (HasOpenPosition)
        {
            // Do not close a position with the same event that opened it.
            var isNewEvent = _entryTimestamp is null || timestamp > _entryTimestamp.Value;
            var normalExit = absZScore < _exitThreshold;
            var timeStop = _maxHoldingSeconds > 0.0
                && _entryTimestamp is not null
                && (timestamp - _entryTimestamp.Value).TotalSeconds >= _maxHoldingSeconds;
            var zStop = _maxAbsZScore > 0.0 && absZScore >= _maxAbsZScore;

            if (isNewEvent && (normalExit || timeStop || zStop))
            {
                // Spread returned to normal / stop triggered — close the position
                return (-_openXQtyLots, -_openYQtyLots);
            }

            return (0, 0);
        }

        if (absZScore <= _entryThreshold || stepResult.Beta <= 0.0)
        {
            return (0, 0);
        }

        (var xQty, var yQty) = ApproximateLotCalculator.CalculateLots(
            stepResult.Beta,
            _lotSizeX,
            _lotSizeY,
            _maxLots);

        if (xQty <= 0 || yQty <= 0)
        {
            return (0, 0);
        }

        // The expected profit from the spread reverting must cover the commissions.
        var expectedProfit = Math.Abs(stepResult.Spread) * yQty * _lotSizeY;
        var fees = _feeRateX * xQty * _lotSizeX * feePriceX
            + _feeRateY * yQty * _lotSizeY * feePriceY;

        if (expectedProfit <= fees)
        {
            return (0, 0);
        }

        if (zScore > _entryThreshold)
        {
            // Y is expensive relative to X: Long X, Short Y
            return (xQty, -yQty);
        }

        // Y is cheap relative to X: Short X, Long Y
        return (-xQty, yQty);
    }

    private double GetDouble(string key, double defaultValue)
    {
        var value = AlgoParams.GetValueOrDefault(key, defaultValue);

        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(key), value,
                $"Parameter '{key}' must be a finite number.");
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

    private static bool IsFinite(PairsKalmanFilter.StepResult result)
        => double.IsFinite(result.Beta)
            && double.IsFinite(result.Alpha)
            && double.IsFinite(result.Spread)
            && double.IsFinite(result.ZScore);
}
