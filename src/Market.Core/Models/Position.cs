namespace Market.Core.Models;

public class Position
{
    private readonly object _lock = new object();

    public ushort AssetId { get; init; }
    public PositionState State { get; private set; } = PositionState.None;
    public decimal Quantity { get; private set; } = 0;
    public decimal Price { get; private set; } = 0;
    public decimal Cash { get; private set; } = 0;
    public decimal Commission { get; private set; } = 0;

    public int GetQtyLots(int lotSize) => ToLots(Quantity / lotSize);

    /// <summary>
    /// Updates the position state when a new trade is executed.
    /// </summary>
    /// <param name="tradeQty">Trade quantity (positive for Buy, negative for Sell)</param>
    /// <param name="tradePrice">Trade price (must be > 0)</param>
    /// <param name="commission">Trade commission in the account currency (non-negative)</param>
    public void Update(decimal tradeQty, decimal tradePrice, decimal commission = 0)
    {
        if (tradePrice <= 0)
        {
            throw new ArgumentException("Trade price must be greater than zero.", nameof(tradePrice));
        }

        if (commission < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(commission), commission, "Commission cannot be negative.");
        }

        if (tradeQty == 0)
        {
            return;
        }

        lock (_lock)
        {
            // Commission always reduces cash flow, regardless of the trade direction.
            Cash -= tradeQty * tradePrice + commission;
            Commission += commission;
            var newQty = Quantity + tradeQty;

            switch (State)
            {
                case PositionState.None:
                    // Opening a position from zero
                    Price = tradePrice;
                    Quantity = newQty;
                    State = newQty > 0 ? PositionState.Long : PositionState.Short;
                    break;

                case PositionState.Long:
                    if (newQty > 0)
                    {
                        // Adding to a Long position -> recalculate the average price only if the volume increased
                        if (tradeQty > 0)
                        {
                            Price = ((Quantity * Price) + (tradeQty * tradePrice)) / newQty;
                        }

                        Quantity = newQty;
                    }
                    else if (newQty < 0)
                    {
                        // Reversal from Long to Short (position flip)
                        Price = tradePrice;
                        Quantity = newQty;
                        State = PositionState.Short;
                    }
                    else
                    {
                        // Full close of a Long position
                        Price = 0;
                        Quantity = 0;
                        State = PositionState.None;
                    }

                    break;

                case PositionState.Short:
                    if (newQty < 0)
                    {
                        // Adding to a Short position -> recalculate the average price (tradeQty is negative in this case)
                        if (tradeQty < 0)
                        {
                            Price = ((Quantity * Price) + (tradeQty * tradePrice)) / newQty;
                        }

                        Quantity = newQty;
                    }
                    else if (newQty > 0)
                    {
                        // Reversal from Short to Long (position flip)
                        Price = tradePrice;
                        Quantity = newQty;
                        State = PositionState.Long;
                    }
                    else
                    {
                        // Full close of a Short position
                        Price = 0;
                        Quantity = 0;
                        State = PositionState.None;
                    }

                    break;
            }
        }
    }

    // Объём в портфеле накапливается из целых лотов, но хранится как decimal.
    // Округление защищает от накопленной дробной части.
    private static int ToLots(decimal quantity) => decimal.ToInt32(decimal.Round(quantity, 0, MidpointRounding.ToZero));
}
