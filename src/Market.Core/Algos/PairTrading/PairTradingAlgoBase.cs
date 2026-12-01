using Market.Core.Models;

namespace Market.Core.Algos.PairTrading;

public abstract class PairTradingAlgoBase : IPairTradingAlgo
{
    private readonly object _sync = new();

    protected OrderBookDepth? _lastDepthX;
    protected OrderBookDepth? _lastDepthY;

    protected Dictionary<string, double> AlgoParams { get; }

    public ushort AssetX { get; }
    public ushort AssetY { get; }

    public Guid StrategyId { get; }

    protected PairTradingAlgoBase(AlgoMetadata metadata)
    {
        AssetX = metadata.AssetX;
        AssetY = metadata.AssetY;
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

            if (book.AssetId == AssetX)
            {
                _lastDepthX = book;
                return ProcessTickX();
            }
            else if (book.AssetId == AssetY)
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

    protected abstract PairTradingSignal? ProcessTickX();
    protected abstract PairTradingSignal? ProcessTickY();
}
