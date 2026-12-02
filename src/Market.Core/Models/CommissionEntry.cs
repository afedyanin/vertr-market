namespace Market.Core.Models;

public class CommissionEntry
{
    public Guid StrategyId { get; init; }

    public ushort AssetId { get; init; }

    public decimal Value { get; init; }
}
