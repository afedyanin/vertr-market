using Market.Core.Models;

namespace Market.Core.Algos.PairTrading;

public abstract class PairTradingAlgoBase : IPairTradingAlgo
{
    private readonly object _sync = new();
    private readonly TimeOnly? _from;
    private readonly TimeOnly? _to;

    protected OrderBookDepth? _lastDepthX;
    protected OrderBookDepth? _lastDepthY;

    protected Dictionary<string, string> AlgoParams { get; }

    public ushort AssetX { get; }
    public ushort AssetY { get; }

    public Guid StrategyId { get; }

    protected PairTradingAlgoBase(AlgoMetadata metadata)
    {
        AssetX = metadata.AssetX;
        AssetY = metadata.AssetY;
        StrategyId = metadata.StrategyId;
        AlgoParams = metadata.AlgoParams;

        _from = metadata.GetOptionalTime(AlgoMetadata.Keys.From);
        _to = metadata.GetOptionalTime(AlgoMetadata.Keys.To);

        if (_from.HasValue && _to.HasValue && _from.Value > _to.Value)
        {
            throw new ArgumentException(
                $"'{AlgoMetadata.Keys.From}' must not be later than '{AlgoMetadata.Keys.To}'.",
                nameof(metadata));
        }
    }

    public virtual PairTradingSignal? ProcessBook(OrderBookDepth book)
    {
        lock (_sync)
        {
            if (book is null)
            {
                return null;
            }

            if (IsOutsideTimeRange(book.Timestamp))
            {
                return null;
            }

            if (!book.IsValid)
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

    private bool IsOutsideTimeRange(DateTime timestamp)
    {
        var time = TimeOnly.FromDateTime(timestamp);
        return (_from.HasValue && time < _from.Value)
            || (_to.HasValue && time > _to.Value);
    }
}
