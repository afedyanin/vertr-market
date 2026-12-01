namespace Market.Core.OrderProcessing;

public class PostOrderResponse
{
    public required PostOrderRequest Request { get; init; }

    public PostOrderOutcome Outcome { get; init; }

    public string? OrderId { get; init; }

    public decimal ExecutedCommission { get; init; }

    public long LotsExecuted { get; init; }
}
