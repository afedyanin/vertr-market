using Market.Core.Models;

namespace Market.Core.Repositories;

/// <summary>
/// Registry of running strategy instances.
/// </summary>
/// <remarks>
/// It is needed so that the execution stream (portfolio) can find an algorithm by
/// <c>StrategyId</c> and pass the actual position to it.
/// </remarks>
public interface IStrategyRegistry
{
    /// <summary>Registers a strategy instance; re-registration replaces it.</summary>
    void Register(IPairTradingAlgo algo);

    /// <summary>Removes a strategy from the registry.</summary>
    bool Remove(Guid strategyId);

    /// <summary>Tries to get a running strategy instance.</summary>
    bool TryGet(Guid strategyId, out IPairTradingAlgo algo);
}
