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

    [Key(7)]
    public DateTime Timestamp { get; set; }

    [Key(8)]
    public long SequentialId { get; set; }

    public override string ToString()
    {
        return $"#{SequentialId} {SignalType} T={Timestamp:O} Beta={Beta:N6} Spread={Spread:N6} Zscore={ZScore:N6} AX={BookX.AssetId} PX={BookX.MidPrice:N2} AY={BookY.AssetId} PY={BookY.MidPrice:N2}";
    }
}

public enum PairTradingSignalType
{
    Nop = 0,
    ShortXLongY = 1,
    LongXShortY = 2,
    Close = 3,
}
