using MessagePack;

namespace Market.Core.Models;

[MessagePackObject]
public record PairTradingSignal
{
    [Key(0)]
    public Guid StrategyId { get; set; }

    [Key(1)]
    public required OrderBookDepth BookX { get; set; }

    [Key(2)]
    public required OrderBookDepth BookY { get; set; }

    [Key(3)]
    public PairTradingSignalType SignalType { get; set; }

    [Key(4)]
    public double Beta { get; set; }

    [Key(5)]
    public double Spread { get; set; }

    [Key(6)]
    public double ZScore { get; set; }

    [IgnoreMember]
    public DateTime Timestamp => BookX.Timestamp > BookY.Timestamp ? BookX.Timestamp : BookY.Timestamp;

    public override string ToString()
    {
        return $"StrategyId={StrategyId} AssetX[Id={BookX.AssetId}; AssetY[Id={BookY.AssetId}; SignalType={SignalType}]";
    }
}

public enum PairTradingSignalType
{
    Nop = 0,
    LongYShortX = 1,
    LongXShortY = 2,
    Close = 3,
}
