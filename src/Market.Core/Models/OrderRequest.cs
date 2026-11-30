namespace Market.Core.Models;

public class OrderRequest
{
    public Guid StrategyId { get; set; }

    public DateTime Timestamp { get; set; }

    public int XQtyLots { get; set; }

    public int YQtyLots { get; set; }

    public required Asset AssetX { get; set; }

    public required Asset AssetY { get; set; }
}
