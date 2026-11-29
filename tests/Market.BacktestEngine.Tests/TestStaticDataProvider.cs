using Market.Core.Models;
using Market.Core.Repositories;

namespace Market.BacktestEngine.Tests;

internal sealed class TestStaticDataProvider : IStaticDataProvider
{
    private readonly Dictionary<ushort, Asset> _assets;

    public TestStaticDataProvider(params (ushort AssetId, decimal LotSize)[] assets)
    {
        _assets = assets.ToDictionary(
            asset => asset.AssetId,
            asset => new Asset
            {
                Id = asset.AssetId,
                LotSize = asset.LotSize,
            });
    }

    public Asset[] GetAll() => [.. _assets.Values];

    public Asset? GetByAssetId(ushort assetId) => _assets.GetValueOrDefault(assetId);

    public Asset? GetByExternalId(string externalId) => null;

    public Asset? GetByTicker(string tickerWithClassCode) => null;

    public Task LoadFrom(
        string relativeDirectory,
        bool recursive = false,
        CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
