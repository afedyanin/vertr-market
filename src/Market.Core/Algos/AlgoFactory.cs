using Market.Core.Algos.PairTrading;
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
            nameof(KalmanMidPriceAlgo) => new KalmanMidPriceAlgo(algoMetadata),
            nameof(KalmanHalfLifeMidPriceAlgo) => new KalmanHalfLifeMidPriceAlgo(algoMetadata),
            nameof(DynamicKalmanMidPriceAlgo) => new DynamicKalmanMidPriceAlgo(algoMetadata),
            nameof(DynamicKalmanVwapAlgo) => new DynamicKalmanVwapAlgo(algoMetadata),
            nameof(KalmanFilterBasicStrategy) => new KalmanFilterBasicStrategy(algoMetadata, staticDataProvider),
            nameof(RandomPairTradingStrategy) => new RandomPairTradingStrategy(algoMetadata, staticDataProvider),
            nameof(DummyRandomAlgo) => new DummyRandomAlgo(algoMetadata),
            _ => throw new NotImplementedException($"Unknown AlgoType={algoMetadata.AlgoType}"),
        };
    }
}
