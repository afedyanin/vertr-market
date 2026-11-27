using Market.Core.Models;

namespace Market.Core.Extensions;

public static class OrderBookDepthExtensions
{
    /// <summary>
    /// Calculates the VWAP for consuming the order book up to the specified volume.
    /// </summary>
    public static double GetVwap(this OrderBookDepth book, double requiredVolume, bool isBuy)
    {
        var levels = isBuy ? book.Asks : book.Bids; // If buying, we hit the sellers' limits (Asks); if selling, the Bids

        // Empty order book or invalid volume: VWAP is undefined (NaN is filtered out by the caller)
        if (levels.Length == 0 || requiredVolume < 0)
        {
            return double.NaN;
        }

        // Zero volume: take the best price
        if (requiredVolume <= 0)
        {
            return levels[0].Price;
        }

        var accumulatedVolume = 0.0;
        var accumulatedCash = 0.0;

        foreach (var level in levels)
        {
            var remainingVolume = requiredVolume - accumulatedVolume;
            if (remainingVolume <= 0)
            {
                break;
            }

            var volumeToTake = Math.Min(remainingVolume, level.Size);
            accumulatedCash += volumeToTake * level.Price;
            accumulatedVolume += volumeToTake;
        }

        // If the order book lacks liquidity for our volume, return the worst price or throw an error
        if (accumulatedVolume < requiredVolume)
        {
            return levels[^1].Price; // Worst available price (market slippage)
        }

        return accumulatedCash / requiredVolume;
    }
    public static Quote GetVwapQuote(this OrderBookDepth book, double requiredVolume)
        => new Quote(book.GetVwap(requiredVolume, false), book.GetVwap(requiredVolume, true));
}
