using Market.Core.Common;
using Market.Core.Models;

namespace Market.Core.Algos.PairTrading;

public abstract class PairTradingAlgoBase : IPairTradingAlgo
{
    private readonly object _sync = new();
    private readonly CronSchedule? _schedule;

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

        var workingTimeCron = metadata.GetOptionalString(AlgoMetadata.Keys.WorkingTimeCron);

        if (workingTimeCron is not null)
        {
            _schedule = CronSchedule.Parse(workingTimeCron);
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

            if (IsOutsideSchedule(book.Timestamp))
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

    private bool IsOutsideSchedule(DateTime timestamp)
        => _schedule is not null && !_schedule.IsMatch(timestamp);
}
