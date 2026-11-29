using Market.Core.Models;
using Market.Core.Repositories;

namespace Market.Core.Algos;

public abstract class PairTradingAlgoBase : IPairTradingAlgo
{
    private readonly object _sync = new();

    protected OrderBookDepth? _lastDepthX;
    protected OrderBookDepth? _lastDepthY;

    protected int _openXQtyLots;
    protected int _openYQtyLots;

    protected Dictionary<string, double> AlgoParams { get; }

    public Asset AssetX { get; }
    public Asset AssetY { get; }
    public Guid StrategyId { get; }

    public bool HasOpenPosition => _openXQtyLots != 0 || _openYQtyLots != 0;

    protected PairTradingAlgoBase(AlgoMetadata metadata, IStaticDataProvider staticDataProvider)
    {
        AssetX = staticDataProvider.GetByAssetId(metadata.AssetX) ?? throw new InvalidOperationException($"Cannot find asset with id={metadata.AssetX}");
        AssetY = staticDataProvider.GetByAssetId(metadata.AssetY) ?? throw new InvalidOperationException($"Cannot find asset with id={metadata.AssetY}");

        StrategyId = metadata.StrategyId;
        AlgoParams = metadata.AlgoParams;
    }

    public virtual PairTradingSignal? ProcessBook(OrderBookDepth book)
    {
        lock (_sync)
        {
            if (book is null || !book.IsValid)
            {
                return null;
            }

            if (book.AssetId == AssetX.Id)
            {
                _lastDepthX = book;
                return ProcessTickX();
            }
            else if (book.AssetId == AssetY.Id)
            {
                _lastDepthY = book;
                return ProcessTickY();
            }
            else
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Reconciles the internal position with the actual portfolio position.
    /// Call it after orders are filled/rejected so that the exit is sized
    /// from the real volume rather than from the strategy's intent.
    /// </summary>
    /// <param name="xQty">Actual position in asset X, in pieces.</param>
    /// <param name="yQty">Actual position in asset Y, in pieces.</param>
    public void ReconcilePosition(decimal xQty, decimal yQty)
    {
        lock (_sync)
        {
            _openXQtyLots = ToLots(xQty / AssetX.LotSize);
            _openYQtyLots = ToLots(yQty / AssetY.LotSize);

            OnAfterReconcile();
        }
    }

    protected virtual void OnAfterReconcile()
    {
    }

    protected abstract PairTradingSignal? ProcessTickX();
    protected abstract PairTradingSignal? ProcessTickY();

    private static int ToLots(decimal quantity)
        => decimal.ToInt32(decimal.Round(quantity, 0, MidpointRounding.ToZero));
}
