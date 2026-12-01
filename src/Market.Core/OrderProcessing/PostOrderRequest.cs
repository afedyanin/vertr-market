using Market.Core.Models;

namespace Market.Core.OrderProcessing;

public record class PostOrderRequest
{
    public Guid StrategyId { get; set; }

    public DateTime Timestamp { get; set; }

    public Guid RequestId { get; set; }

    public required Asset Asset { get; set; }

    public long QtyLots { get; set; }

    // TODO: Price per lot? Requires recalculation
    public decimal Price { get; set; }
}
