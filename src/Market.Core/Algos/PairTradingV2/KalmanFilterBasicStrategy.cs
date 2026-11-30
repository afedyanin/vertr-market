using Market.Core.Algos.Common;
using Market.Core.Models;

namespace Market.Core.Algos.PairTradingV2;

/// <summary>
/// Basic Kalman filter pair trading strategy.
/// </summary>
public class KalmanFilterBasicStrategy : PairTradingAlgoBase
{
    private readonly PairsKalmanFilter _kalmanFilter;

    private readonly double _entryThreshold;
    private readonly double _exitThreshold;
    private readonly int _warmupTicks;
    private readonly double _priceRatio;

    private DateTime _lastProcessedTimestamp = DateTime.MinValue;

    private int _processedTicks;

    public KalmanFilterBasicStrategy(AlgoMetadata metadata) : base(metadata)
    {
        var delta = metadata.GetDouble(AlgoMetadata.Keys.Delta, 1e-4);
        var obsNoise = metadata.GetDouble(AlgoMetadata.Keys.ObsNoise, 1.0);
        _kalmanFilter = new PairsKalmanFilter(delta, obsNoise);

        _priceRatio = metadata.GetDouble(AlgoMetadata.Keys.PriceRatio, 1.0);
        _entryThreshold = metadata.GetDouble(AlgoMetadata.Keys.EntryThreshold, 2.0);
        _exitThreshold = metadata.GetDouble(AlgoMetadata.Keys.ExitThreshold, 0.5);
        _warmupTicks = metadata.GetInt(AlgoMetadata.Keys.WarmupTicks, 50, min: 0);

        ValidateParams(metadata);
    }

    // X is only remembered in the base class. The filter is updated on Y,
    // so a single pair of books is not processed twice.
    protected override PairTradingSignal? ProcessTickX() => null;

    protected override PairTradingSignal? ProcessTickY() => ProcessTick();

    private PairTradingSignal? ProcessTick()
    {
        if (_lastDepthX is null || _lastDepthY is null)
        {
            return null;
        }

        if (_lastDepthY.Timestamp <= _lastProcessedTimestamp)
        {
            return null;
        }

        var rawPriceX = _lastDepthX.MidPrice;
        var rawPriceY = _lastDepthY.MidPrice;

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

        if (!stepResult.IsFinite)
        {
            _kalmanFilter.Reset();
            return null;
        }

        if (_processedTicks <= _warmupTicks)
        {
            return null;
        }

        var signalType = GetSignalType(stepResult);

        if (signalType == PairTradingSignalType.Nop)
        {
            return null;
        }

        var signal = new PairTradingSignal
        {
            StrategyId = StrategyId,
            BookX = _lastDepthX,
            BookY = _lastDepthY,
            SignalType = signalType,
            Beta = stepResult.Beta,
            Spread = stepResult.Spread,
            ZScore = stepResult.ZScore,
        };

        signal.Params[SignalParamKeys.PriceX] = priceX;
        signal.Params[SignalParamKeys.PriceY] = priceY;
        signal.Params[SignalParamKeys.Alpha] = stepResult.Alpha;
        signal.Params[SignalParamKeys.Beta] = stepResult.Beta;
        signal.Params[SignalParamKeys.Spread] = stepResult.Spread;
        signal.Params[SignalParamKeys.ZScore] = stepResult.ZScore;

        return signal;
    }

    private PairTradingSignalType GetSignalType(PairsKalmanFilter.StepResult stepResult)
    {
        var zScore = stepResult.ZScore;

        if (Math.Abs(zScore) < _exitThreshold)
        {
            // Спред вернулся в норму, фиксируем прибыль
            return PairTradingSignalType.Close;
        }

        if (zScore > _entryThreshold)
        {
            return PairTradingSignalType.LongXShortY;
        }
        else if (zScore < -_entryThreshold)
        {
            // Y is cheap relative to X: Short X, Long Y
            return PairTradingSignalType.LongYShortX;
        }

        return PairTradingSignalType.Nop;
    }

    private void ValidateParams(AlgoMetadata metadata)
    {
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
    }
}
