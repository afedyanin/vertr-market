using System.Globalization;

namespace Market.BacktestEngine;

/// <summary>
/// Validated arguments for a backtest run.
/// </summary>
public sealed record BacktestArguments(
    string DataFilePath,
    string AlgoMetadataFilePath,
    string StaticDataDirectory,
    string OutputFilePath,
    DateTime? FromUtc,
    DateTime? ToUtc,
    double SlippagePercent,
    double CommissionPercent);

/// <summary>
/// Parses the backtester's command-line arguments.
/// </summary>
public static class BacktestArgumentsParser
{
    public const string DefaultOutputFilePath = "portfolio.json";

    public const string DefaultStaticDataDirectory = "JsonStaticData";

    public const string Usage = """
        Market.BacktestEngine — offline backtest of a trading strategy.

        Required parameters:
          --data <path>               Historical order book file (books_*.bin.gz).
          --metadata <path>           JSON file with the strategy's AlgoMetadata.

        Optional parameters:
          --static-data <path>        Directory with asset JSON files (JsonStaticData by default).
          --output <path>             Where to save the Portfolio as JSON (portfolio.json by default).
          --from <date-time>          Start of the interval (inclusive), ISO 8601; UTC if no zone is specified.
          --to <date-time>            End of the interval (inclusive), ISO 8601; UTC if no zone is specified.
          --slippage-percent <value>  Slippage in percent, 0 by default.
          --commission-percent <value> Commission as a percentage of volume, 0 by default.
          -h, --help                  Show this help.

        Example:
          dotnet run --project src/Market.BacktestEngine -- \
            --data tests/Market.Core.Tests/Data/books_2026-10-05.bin.gz \
            --metadata metadata.json \
            --static-data src/Market.Gateways.Tinvest/JsonStaticData \
            --from 2026-10-05T10:00:00Z \
            --to 2026-10-05T18:00:00Z \
            --output portfolio.json
        """;

    public static bool IsHelpRequested(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        foreach (var arg in args)
        {
            if (arg is "--help" or "-h")
            {
                return true;
            }
        }

        return false;
    }

    public static BacktestArguments Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        string? dataFilePath = null;
        string? metadataFilePath = null;
        string? staticDataDirectory = null;
        string? outputFilePath = null;
        DateTime? fromUtc = null;
        DateTime? toUtc = null;
        var slippagePercent = default(double?);
        var commissionPercent = default(double?);

        for (var i = 0; i < args.Count; i++)
        {
            var option = args[i];

            switch (option)
            {
                case "--data":
                    EnsureNotSet(dataFilePath, option);
                    dataFilePath = ReadValue(args, ref i);
                    break;

                case "--metadata":
                    EnsureNotSet(metadataFilePath, option);
                    metadataFilePath = ReadValue(args, ref i);
                    break;

                case "--static-data":
                    EnsureNotSet(staticDataDirectory, option);
                    staticDataDirectory = ReadValue(args, ref i);
                    break;

                case "--output":
                    EnsureNotSet(outputFilePath, option);
                    outputFilePath = ReadValue(args, ref i);
                    break;

                case "--from":
                    EnsureNotSet(fromUtc, option);
                    fromUtc = ParseUtcDate(ReadValue(args, ref i), option);
                    break;

                case "--to":
                    EnsureNotSet(toUtc, option);
                    toUtc = ParseUtcDate(ReadValue(args, ref i), option);
                    break;

                case "--slippage-percent":
                    EnsureNotSet(slippagePercent, option);
                    slippagePercent = ParsePercent(ReadValue(args, ref i), option);
                    break;

                case "--commission-percent":
                    EnsureNotSet(commissionPercent, option);
                    commissionPercent = ParsePercent(ReadValue(args, ref i), option);
                    break;

                default:
                    throw new BacktestConfigurationException(
                        $"Unknown argument '{option}'. Use --help to see the list of parameters.");
            }
        }

        if (dataFilePath is null)
        {
            throw new BacktestConfigurationException("Required parameter '--data' is not specified.");
        }

        if (metadataFilePath is null)
        {
            throw new BacktestConfigurationException("Required parameter '--metadata' is not specified.");
        }

        if (fromUtc is not null && toUtc is not null && fromUtc > toUtc)
        {
            throw new BacktestConfigurationException(
                $"'--from' ({fromUtc:O}) must not be later than '--to' ({toUtc:O}).");
        }

        return new BacktestArguments(
            dataFilePath,
            metadataFilePath,
            staticDataDirectory ?? DefaultStaticDataDirectory,
            outputFilePath ?? DefaultOutputFilePath,
            fromUtc,
            toUtc,
            slippagePercent ?? 0.0,
            commissionPercent ?? 0.0);
    }

    private static string ReadValue(IReadOnlyList<string> args, ref int index)
    {
        var option = args[index];

        if (index + 1 >= args.Count)
        {
            throw new BacktestConfigurationException($"Value for '{option}' is not specified.");
        }

        var value = args[++index];

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new BacktestConfigurationException($"Value for '{option}' is empty.");
        }

        return value;
    }

    private static DateTime ParseUtcDate(string value, string option)
    {
        if (!DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var parsed))
        {
            throw new BacktestConfigurationException(
                $"Invalid date for '{option}': '{value}'. Use ISO 8601, for example 2026-10-05T10:00:00Z.");
        }

        return parsed.UtcDateTime;
    }

    private static double ParsePercent(string value, string option)
    {
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            || !double.IsFinite(parsed)
            || parsed < 0.0
            || parsed >= 100.0)
        {
            throw new BacktestConfigurationException(
                $"Invalid value for '{option}': '{value}'. Expected a number in the interval [0, 100).");
        }

        return parsed;
    }

    private static void EnsureNotSet(object? value, string option)
    {
        if (value is not null)
        {
            throw new BacktestConfigurationException($"Parameter '{option}' is specified more than once.");
        }
    }
}
