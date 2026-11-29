namespace Market.Core.Models;

/// <summary>
/// An algorithm that can accept the actual position from execution.
/// </summary>
/// <remarks>
/// Called after each executed trade has been applied to the portfolio.
/// Quantities are absolute current positions in pieces (units of the
/// underlying asset), not lots and not deltas. Strategies convert them to lots
/// themselves using the lot sizes from <see cref="Market.Core.Repositories.IStaticDataProvider"/>.
/// </remarks>
public interface IPositionReconcilable : IPairTradingAlgo
{
    /// <summary>
    /// Reconciles the internal position state with the actual portfolio position.
    /// </summary>
    /// <param name="xQty">Current position in <see cref="IPairTradingAlgo.AssetX"/>, in pieces.</param>
    /// <param name="yQty">Current position in <see cref="IPairTradingAlgo.AssetY"/>, in pieces.</param>
    void ReconcilePosition(decimal xQty, decimal yQty);
}
