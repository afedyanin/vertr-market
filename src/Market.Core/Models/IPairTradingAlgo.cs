namespace Market.Core.Models;

public interface IPairTradingAlgo
{
    public Guid StrategyId { get; }
    public Asset AssetX { get; }
    public Asset AssetY { get; }

    public PairTradingSignal? ProcessBook(OrderBookDepth book);
    void ReconcilePosition(decimal xQty, decimal yQty);
}
