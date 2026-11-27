using MessagePack;
using System.Text.Json.Serialization;

namespace Market.Core.Models;

[MessagePackObject]
public class OrderBookDepth
{
    [Key(0)]
    public DateTime Timestamp { get; }

    [Key(1)]
    public ushort AssetId { get; }

    [Key(2)]
    public OrderBookLevel[] Bids { get; } // Buyers (sorted from best/highest to worst)

    [Key(3)]
    public OrderBookLevel[] Asks { get; } // Sellers (sorted from best/lowest to worst)

    [IgnoreMember]
    public double? BestBid => Bids is { Length: > 0 } ? Bids[0].Price : null;

    [IgnoreMember]
    public double? BestAsk => Asks is { Length: > 0 } ? Asks[0].Price : null;

    [IgnoreMember]
    public double? MidPrice => (BestBid.HasValue && BestAsk.HasValue)
        ? (BestBid.Value + BestAsk.Value) / 2.0
        : null;

    /// <summary>
    /// The order book is usable for calculations only if both sides (bid and ask) are present.
    /// A one-sided/empty order book contains no valid prices and must be skipped.
    /// </summary>
    [IgnoreMember]
    public bool IsValid => BestBid is > 0 && BestAsk is > 0;

    public OrderBookDepth(
        DateTime timestamp,
        ushort assetId,
        OrderBookLevel[] bids,
        OrderBookLevel[] asks)
    {
        Timestamp = timestamp;
        AssetId = assetId;
        Bids = bids;
        Asks = asks;
    }
}

[MessagePackObject]
public readonly struct OrderBookLevel
{
    [Key(0)]
    public double Price { get; }

    [Key(1)]
    public double Size { get; }

    // The attribute is required: System.Text.Json (transport over Redis) does not use
    // a value type's parameterized constructor automatically. Without it,
    // deserialization produces default(OrderBookLevel) with Price=Size=0.
    [JsonConstructor]
    public OrderBookLevel(double price, double size)
    {
        Price = price;
        Size = size;
    }
}
