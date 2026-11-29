using Market.Core.Algos.PairTradingV2;
using Market.Core.Models;
using Market.Core.Repositories;

namespace Market.Core.Algos;

public static class AlgoFactory
{
    public static IPairTradingAlgo Create(
        AlgoMetadata algoMetadata,
        IStaticDataProvider staticDataProvider)
    {
        ArgumentNullException.ThrowIfNull(algoMetadata);
        ArgumentNullException.ThrowIfNull(staticDataProvider);

        return algoMetadata.AlgoType switch
        {
            nameof(KalmanFilterBasicStrategy) => new KalmanFilterBasicStrategy(algoMetadata, staticDataProvider),
            nameof(RandomPairTradingStrategy) => new RandomPairTradingStrategy(algoMetadata, staticDataProvider),
            _ => throw new NotImplementedException($"Unknown AlgoType={algoMetadata.AlgoType}"),
        };
    }
}
