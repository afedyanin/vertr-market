using Market.Core.Algos.Common;
using Market.Core.Models;

namespace Market.Core.Algos.PairTradingV2;

/// <summary>
/// Случайная парная стратегия: с заданной интенсивностью открывает рыночные
/// пары (Long X / Short Y или Short X / Long Y) и случайным образом их
/// закрывает.
/// </summary>
/// <remarks>
/// <para>
/// Событием считается новая книга по <see cref="PairTradingAlgoBase.AssetY"/>:
/// X-книга только запоминается, поэтому одна пара стаканов не обрабатывается
/// дважды. Это тот же принцип, что и в
/// <see cref="KalmanFilterBasicStrategy"/>.
/// </para>
/// <para>
/// Интенсивность задаётся в событиях в минуту и не зависит от частоты потока:
/// вероятность срабатывания на интервале <c>dt</c> считается как
/// <c>1 - exp(-intensity * dt / 60)</c> (пуассоновский поток). Поэтому
/// стратегия ведёт себя одинаково на данных с разной частотой обновлений.
/// </para>
/// <para>
/// Параметры <c>AlgoParams</c>:
/// <list type="bullet">
/// <item><c>EntryIntensityPerMinute</c> — среднее число открытий пары в минуту
/// (по умолчанию <c>1</c>; <c>0</c> отключает входы).</item>
/// <item><c>ExitIntensityPerMinute</c> — среднее число случайных закрытий в
/// минуту (по умолчанию <c>1</c>; <c>0</c> отключает случайные выходы).</item>
/// <item><c>MaxHoldingSeconds</c> — принудительное закрытие по времени
/// (<c>0</c> — выключено).</item>
/// <item><c>InitialBeta</c>, <c>LotSizeX</c>, <c>LotSizeY</c>, <c>MaxLots</c> —
/// соотношение и ограничение размеров ног.</item>
/// <item><c>RandomSeed</c> — seed генератора случайных чисел для
/// воспроизводимых прогонов. Если не задан, выводится из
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

    public RandomPairTradingStrategy(AlgoMetadata metadata) : base(metadata)
    {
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

        _lotSizeX = GetInt(AlgoMetadata.Keys.LotSizeX, 1, min: 1);
        _lotSizeY = GetInt(AlgoMetadata.Keys.LotSizeY, 1, min: 1);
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
    /// Сверяет внутреннюю позицию с фактической позицией портфеля.
    /// </summary>
    public void ReconcilePosition(int xQtyLots, int yQtyLots)
    {
        lock (_sync)
        {
            _openXQtyLots = xQtyLots;
            _openYQtyLots = yQtyLots;

            if (!HasOpenPosition)
            {
                _entryTimestamp = null;
            }
        }
    }

    // Сигналы генерируются только по событию Y, чтобы одна пара стаканов
    // не давала два независимых решения.
    protected override PairTradingSignal? ProcessTickX() => null;

    protected override PairTradingSignal? ProcessTickY() => ProcessTick();

    private PairTradingSignal? ProcessTick()
    {
        if (_lastDepthX is null || _lastDepthY is null)
        {
            return null;
        }

        var timestamp = _lastDepthY.Timestamp;

        // Защита от повторной обработки одной и той же книги Y.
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

        // Закрываем ровно то, что реально открыто: после частичных исполнений
        // объёмы могут отличаться от изначального намерения.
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
