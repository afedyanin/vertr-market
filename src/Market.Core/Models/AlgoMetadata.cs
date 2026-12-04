using System.Globalization;
using System.Text.Json.Serialization;

namespace Market.Core.Models;

public record class AlgoMetadata
{
    public static class Keys
    {
        public const string Delta = nameof(Delta);
        public const string ObsNoise = nameof(ObsNoise);
        public const string EntryThreshold = nameof(EntryThreshold);
        public const string ExitThreshold = nameof(ExitThreshold);
        public const string WarmupTicks = nameof(WarmupTicks);
        public const string MaxHoldingSeconds = nameof(MaxHoldingSeconds);
        public const string PriceRatio = nameof(PriceRatio); // PriceX = PriceRatio * PriceX (normalizes X before the filter)
        public const string From = nameof(From); // Inclusive lower bound of the processed time of day (date part is ignored)
        public const string To = nameof(To); // Inclusive upper bound of the processed time of day (date part is ignored)
    }

    public Guid StrategyId { get; init; }
    public ushort AssetX { get; init; }
    public ushort AssetY { get; init; }

    [JsonConverter(typeof(AlgoParamsConverter))]
    public Dictionary<string, string> AlgoParams { get; init; } = [];

    public required string AlgoType { get; init; }

    public override string ToString()
    {
        var items = string.Join(';', AlgoParams.Select(p => $"{p.Key}={p.Value}"));
        return $"{AlgoType} X={AssetX} Y={AssetY} StrategyId={StrategyId} Params=[{items}]";
    }

    public double GetDouble(string key, double defaultValue)
    {
        if (!TryGetRawValue(key, out var raw))
        {
            return ValidateDouble(key, defaultValue);
        }

        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            throw new ArgumentOutOfRangeException(nameof(key), raw,
                $"Parameter '{key}' must be a finite non-negative number.");
        }

        return ValidateDouble(key, value);
    }

    public int GetInt(string key, int defaultValue, int min)
    {
        var value = GetOptionalInt(key) ?? defaultValue;

        if (value < min)
        {
            throw new ArgumentOutOfRangeException(nameof(key), value,
                $"Parameter '{key}' must be >= {min}.");
        }

        return value;
    }

    public int? GetOptionalInt(string key)
    {
        if (!TryGetRawValue(key, out var raw))
        {
            return null;
        }

        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var rawValue)
            || !double.IsFinite(rawValue) || rawValue != Math.Truncate(rawValue)
            || rawValue < int.MinValue || rawValue > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(key), raw,
                $"Parameter '{key}' must be an integer.");
        }

        return (int)rawValue;
    }

    public TimeOnly? GetOptionalTime(string key)
    {
        if (!TryGetRawValue(key, out var raw))
        {
            return null;
        }

        if (!TimeOnly.TryParse(
                raw,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var value))
        {
            throw new ArgumentOutOfRangeException(nameof(key), raw,
                $"Parameter '{key}' must be a time of day, for example '09:30'.");
        }

        return value;
    }

    private bool TryGetRawValue(string key, out string raw)
    {
        if (AlgoParams.TryGetValue(key, out var value))
        {
            raw = value;
            return true;
        }

        raw = string.Empty;
        return false;
    }

    private static double ValidateDouble(string key, double value)
    {
        if (!double.IsFinite(value) || value < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(key), value,
                $"Parameter '{key}' must be a finite non-negative number.");
        }

        return value;
    }
}
