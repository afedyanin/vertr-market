
namespace Market.Core.Models;

public record MyTrade
{
    public long? SignalSequentialId { get; set; }
    public Guid? StrategyId { get; set; }
    public string? OrderId { get; init; }
    public string? TradeId { get; init; }
    public ushort AssetId { get; init; }
    public DateTime Timestamp { get; init; }
    public decimal Qty { get; init; }
    public decimal Price { get; init; }

    public override string ToString()
    {
        return $"#{SignalSequentialId} A={AssetId} T={Timestamp:O} P={Price} Q={Qty} V={Price * Qty} Strategy={StrategyId}";
    }
}
