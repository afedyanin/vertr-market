
namespace Market.Core.Models;

public record MyTrade
{
    public Guid? StrategyId { get; set; }
    public string? OrderId { get; init; }
    public string? TradeId { get; init; }
    public ushort AssetId { get; init; }
    public DateTime Timestamp { get; init; }
    public decimal Qty { get; init; }
    public decimal Price { get; init; }

    /// <summary>
    /// Commission for the trade in the account currency. The value is non-negative and
    /// reduces the portfolio's cash flow.
    /// </summary>
    public decimal Commission { get; init; }
}
