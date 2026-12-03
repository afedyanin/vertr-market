namespace Market.Core.Models;

public record class AlgoMetadata
{
    public static class Keys
    {
        public const string InitialBeta = nameof(InitialBeta);
        public const string InitialErrorCovariance = nameof(InitialErrorCovariance);
        public const string Q = nameof(Q);
        public const string R = nameof(R);
        public const string Delta = nameof(Delta);
        public const string ObsNoise = nameof(ObsNoise);
        public const string LotSizeX = nameof(LotSizeX);
        public const string LotSizeY = nameof(LotSizeY);
        public const string EntryThreshold = nameof(EntryThreshold);
        public const string ExitThreshold = nameof(ExitThreshold);
        public const string RequiredYQty = nameof(RequiredYQty);
        public const string FeeRateX = nameof(FeeRateX);
        public const string FeeRateY = nameof(FeeRateY);
        public const string MaxLots = nameof(MaxLots);
        public const string WarmupTicks = nameof(WarmupTicks);
        public const string MaxHoldingSeconds = nameof(MaxHoldingSeconds);
        public const string MaxAbsZScore = nameof(MaxAbsZScore);
        public const string EntryIntensityPerMinute = nameof(EntryIntensityPerMinute);
        public const string ExitIntensityPerMinute = nameof(ExitIntensityPerMinute);
        public const string RandomSeed = nameof(RandomSeed);
        public const string PriceRatio = nameof(PriceRatio); // PriceX = PriceRatio * PriceX (normalizes X before the filter)
    }

    public Guid StrategyId { get; init; }
    public ushort AssetX { get; init; }
    public ushort AssetY { get; init; }
    public Dictionary<string, double> AlgoParams { get; init; } = [];
    public required string AlgoType { get; init; }

    public override string ToString()
    {
        var items = string.Join(';', AlgoParams.Select(p => $"{p.Key}={p.Value:N6}"));
        return $"{AlgoType} X={AssetX} Y={AssetY} StrategyId={StrategyId} Params=[{items}]";
    }

    public double GetDouble(string key, double defaultValue)
    {
        var value = AlgoParams.GetValueOrDefault(key, defaultValue);

        if (!double.IsFinite(value) || value < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(key), value,
                $"Parameter '{key}' must be a finite non-negative number.");
        }

        return value;
    }

    public int GetInt(string key, int defaultValue, int min)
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

    public int? GetOptionalInt(string key)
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
