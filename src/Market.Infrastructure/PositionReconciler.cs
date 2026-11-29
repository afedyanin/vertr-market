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
/// in pieces and no longer calculates the position from its own intentions.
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

        var xQty = portfolio.Get(algo.AssetX)?.Quantity ?? 0m;
        var yQty = portfolio.Get(algo.AssetY)?.Quantity ?? 0m;

        reconcilable.ReconcilePosition(xQty, yQty);

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug(
                "Position reconciled. StrategyId={StrategyId} AssetX={AssetX} XQty={XQty} AssetY={AssetY} YQty={YQty}",
                portfolio.StrategyId,
                algo.AssetX,
                xQty,
                algo.AssetY,
                yQty);
        }

        return true;
    }
}
