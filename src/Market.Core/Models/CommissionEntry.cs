namespace Market.Core.Models;

public class CommissionEntry
{
    public Guid StrategyId { get; init; }

    public ushort AssetId { get; init; }

    public decimal Commission { get; init; }
}
