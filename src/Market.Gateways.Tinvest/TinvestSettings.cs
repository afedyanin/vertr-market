using Tinkoff.InvestApi;

namespace Market.Gateways.Tinvest;

public class TinvestSettings
{
    public InvestApiSettings? InvestApiSettings { get; set; }

    public bool DataStreamEnabled { get; set; }

    public bool TradesStreamEnabled { get; set; }

    public int OrderBookDepth { get; set; }

    public string[] Subscriptions { get; set; } = [];

    public string OutputDirectory { get; set; } = "tinvest";

    public string StaticDataDirectory { get; set; } = "JsonStaticData";

    public TimeSpan TradeAggergationInterval { get; set; } = TimeSpan.FromSeconds(5);

    public string AccountId { get; set; } = string.Empty;

    /// <summary>
    /// Timeout of a T-Invest request to place or cancel an order.
    /// <see cref="TimeSpan.Zero"/> disables the timeout.
    /// </summary>
    public TimeSpan OrderRequestTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Maximum age of a trading signal. Stale signals are
    /// discarded so as not to enter on a spread that has already moved.
    /// <see cref="TimeSpan.Zero"/> disables the check.
    /// </summary>
    public TimeSpan SignalMaxAge { get; set; } = TimeSpan.FromSeconds(5);
}
