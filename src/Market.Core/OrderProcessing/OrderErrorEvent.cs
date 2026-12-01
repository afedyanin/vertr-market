namespace Market.Core.OrderProcessing;

public record OrderErrorEvent(
    Guid StrategyId,
    Guid OrderRequestId,
    ushort AssetId,
    string? Error,
    DateTimeOffset Timestamp);

