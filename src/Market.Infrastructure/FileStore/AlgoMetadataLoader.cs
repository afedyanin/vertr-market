using System.Text.Json;
using Market.Core.Models;

namespace Market.Infrastructure.FileStore;

/// <summary>
/// Loads and validates strategy metadata for backtesting.
/// </summary>
public static class AlgoMetadataLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>
    /// Reads <see cref="AlgoMetadata"/> from a JSON file.
    /// </summary>
    public static AlgoMetadata Load(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!File.Exists(filePath))
        {
            throw new InvalidOperationException($"Metadata file not found: {filePath}");
        }

        return ParseJson(File.ReadAllText(filePath));
    }

    /// <summary>
    /// Parses and validates strategy metadata JSON.
    /// </summary>
    public static AlgoMetadata ParseJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        AlgoMetadata? metadata;

        try
        {
            metadata = JsonSerializer.Deserialize<AlgoMetadata>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Invalid strategy metadata JSON: {ex.Message}", ex);
        }

        if (metadata is null)
        {
            throw new InvalidOperationException("Strategy metadata JSON is empty.");
        }

        Validate(metadata);
        return metadata;
    }

    private static void Validate(AlgoMetadata metadata)
    {
        if (metadata.StrategyId == Guid.Empty)
        {
            throw new InvalidOperationException("'strategyId' is not specified in the metadata.");
        }

        if (string.IsNullOrWhiteSpace(metadata.AlgoType))
        {
            throw new InvalidOperationException("'algoType' is not specified in the metadata.");
        }

        if (metadata.AssetX == metadata.AssetY)
        {
            throw new InvalidOperationException(
                $"'assetX' and 'assetY' must be different, got {metadata.AssetX}.");
        }
    }
}
