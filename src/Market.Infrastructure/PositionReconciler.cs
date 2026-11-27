using Market.Core.Models;
using Market.Core.Repositories;
using Microsoft.Extensions.Logging;

namespace Market.Infrastructure;

/// <summary>
/// Passes the portfolio's actual position to the strategy.
/// </summary>
/// <remarks>
/// The execution stream applies trades to <see cref="Portfolio"/>, then
/// calls <see cref="TryReconcile"/>. The strategy receives absolute volumes
/// in lots and no longer calculates the position from its own intentions.
/// </remarks>
public sealed class PositionReconciler
{
    private readonly IStrategyRegistry _strategies;
    private readonly ILogger<PositionReconciler> _logger;

    public PositionReconciler(IStrategyRegistry strategies, ILogger<PositionReconciler> logger)
    {
        _strategies = strategies ?? throw new ArgumentNullException(nameof(strategies));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Reconciles the portfolio position with the strategy.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> if the strategy is found and can accept
    /// the actual position; otherwise <see langword="false"/>.
    /// </returns>
    public bool TryReconcile(Portfolio portfolio)
    {
        ArgumentNullException.ThrowIfNull(portfolio);

        if (!_strategies.TryGet(portfolio.StrategyId, out var algo))
        {
            return false;
        }

        if (algo is not IPositionReconcilable reconcilable)
        {
            return false;
        }

        var xQtyLots = ToLots(portfolio.Get(algo.AssetX)?.Quantity ?? 0m);
        var yQtyLots = ToLots(portfolio.Get(algo.AssetY)?.Quantity ?? 0m);

        reconcilable.ReconcilePosition(xQtyLots, yQtyLots);

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug(
                "Position reconciled. StrategyId={StrategyId} AssetX={AssetX} XQtyLots={XQtyLots} AssetY={AssetY} YQtyLots={YQtyLots}",
                portfolio.StrategyId,
                algo.AssetX,
                xQtyLots,
                algo.AssetY,
                yQtyLots);
        }

        return true;
    }

    // The portfolio volume accumulates from whole lots but is stored as decimal.
    // Rounding protects against accumulated fractional parts.
    private static int ToLots(decimal quantity) => decimal.ToInt32(decimal.Round(quantity, 0, MidpointRounding.ToZero));
}
