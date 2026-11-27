namespace Market.Core.Models;

/// <summary>
/// An algorithm that can accept the actual position from execution.
/// </summary>
/// <remarks>
/// Called after each executed trade has been applied to the portfolio.
/// </remarks>
public interface IPositionReconcilable : IPairTradingAlgo
{
    /// <summary>
    /// Reconciles the internal position state with the actual portfolio position.
    /// </summary>
    void ReconcilePosition(decimal xQty, decimal yQty);
}
