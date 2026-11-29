using System.Collections.Frozen;
using System.Text.Json;
using Market.Core.Models;
using Market.Core.Repositories;

namespace Market.Infrastructure.Repositories;

internal sealed class JsonStaticDataProvider : IStaticDataProvider
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private FrozenDictionary<ushort, Asset>? _assetsById;
    private FrozenDictionary<string, Asset>? _assetsByExternalId;
    private FrozenDictionary<string, Asset>? _assetsByTicker;

    public async Task LoadFrom(string relativeDirectory, bool recursive = false, CancellationToken cancellationToken = default)
    {
        var baseDir = Directory.GetCurrentDirectory();
        var fullPath = Path.GetFullPath(Path.Combine(baseDir, relativeDirectory));

        if (!Directory.Exists(fullPath))
        {
            throw new DirectoryNotFoundException($"Directory not found: {fullPath}");
        }

        var option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        var files = Directory.GetFiles(fullPath, "*.json", option);

        var assets = new List<Asset>();
        foreach (var file in files)
        {
            var items = await ReadArrayAsync(file, cancellationToken);
            assets.AddRange(items);
        }

        var assetsById = new Dictionary<ushort, Asset>();
        var assetsByExternalId = new Dictionary<string, Asset>();
        var assetsByTicker = new Dictionary<string, Asset>();

        foreach (var asset in assets)
        {
            assetsById[asset.Id] = asset;

            if (!string.IsNullOrEmpty(asset.ExternalId))
            {
                assetsByExternalId[asset.ExternalId] = asset;
            }

            var tickerKey = IStaticDataProvider.ComposeTicker(asset.ClassCode, asset.Ticker);
            assetsByTicker[tickerKey] = asset;
        }

        _assetsById = assetsById.ToFrozenDictionary();
        _assetsByExternalId = assetsByExternalId.ToFrozenDictionary();
        _assetsByTicker = assetsByTicker.ToFrozenDictionary();
    }

    public Asset[] GetAll()
        => _assetsById?.Values.ToArray() ?? [];

    public Asset? GetByAssetId(ushort assetId)
    {
        Asset? asset = null;
        _assetsById?.TryGetValue(assetId, out asset);
        return asset;
    }

    public Asset? GetByExternalId(string externalId)
    {
        Asset? asset = null;
        _assetsByExternalId?.TryGetValue(externalId, out asset);
        return asset;
    }

    public Asset? GetByTicker(string tickerWithClassCode)
    {
        Asset? asset = null;
        _assetsByTicker?.TryGetValue(tickerWithClassCode, out asset);
        return asset;
    }

    private static async Task<IEnumerable<Asset>> ReadArrayAsync(string path, CancellationToken ct = default)
    {
        await using var stream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 64 * 1024, options: FileOptions.Asynchronous | FileOptions.SequentialScan);

        return await JsonSerializer.DeserializeAsync<Asset[]>(stream, SerializerOptions, ct) ?? [];
    }
}
