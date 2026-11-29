namespace Market.Core.Repositories;

/// <summary>
/// Extension methods for <see cref="IStaticDataProvider"/>.
/// </summary>
public static class StaticDataProviderExtensions
{
    /// <summary>
    /// Returns the lot size of the asset in pieces.
    /// </summary>
    /// <param name="staticDataProvider">Static data provider.</param>
    /// <param name="assetId">Asset identifier.</param>
    /// <returns>Lot size as a positive integer.</returns>
    /// <exception cref="InvalidOperationException">
    /// The asset is not found or its lot size is not a positive integer.
    /// </exception>
    public static int GetLotSize(this IStaticDataProvider staticDataProvider, ushort assetId)
    {
        ArgumentNullException.ThrowIfNull(staticDataProvider);

        var asset = staticDataProvider.GetByAssetId(assetId)
            ?? throw new InvalidOperationException(
                $"Asset {assetId} is not found in the static data provider.");

        if (asset.LotSize < 1m || asset.LotSize != decimal.Truncate(asset.LotSize))
        {
            throw new InvalidOperationException(
                $"Lot size of asset {assetId} must be a positive integer, but was {asset.LotSize}.");
        }

        return decimal.ToInt32(asset.LotSize);
    }
}
