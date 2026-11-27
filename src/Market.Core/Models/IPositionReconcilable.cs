namespace Market.Core.Models;

/// <summary>
/// An algorithm that can accept the actual position from execution.
/// </summary>
/// <remarks>
/// Called after each executed trade has been applied to the portfolio.
/// Quantities are passed in lots and represent the absolute current position,
/// not a delta.
/// </remarks>
public interface IPositionReconcilable : IPairTradingAlgo
{
    /// <summary>
    /// Reconciles the internal position state with the actual portfolio position.
    /// </summary>
    /// <param name="xQtyLots">Current position in <see cref="IPairTradingAlgo.AssetX"/>, in lots.</param>
    /// <param name="yQtyLots">Current position in <see cref="IPairTradingAlgo.AssetY"/>, in lots.</param>
    void ReconcilePosition(int xQtyLots, int yQtyLots);
}
