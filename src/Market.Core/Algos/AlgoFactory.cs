using Market.Core.Algos.PairTradingV2;
using Market.Core.Models;

namespace Market.Core.Algos;

public static class AlgoFactory
{
    public static IPairTradingAlgo Create(AlgoMetadata algoMetadata)
    {
        return algoMetadata.AlgoType switch
        {
            nameof(KalmanFilterBasicStrategy) => new KalmanFilterBasicStrategy(algoMetadata),
            _ => throw new NotImplementedException($"Unknown AlgoType={algoMetadata.AlgoType}"),
        };
    }
}
