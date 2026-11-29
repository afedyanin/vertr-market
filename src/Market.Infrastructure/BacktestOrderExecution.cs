using Market.Core.Models;
using Market.Core.Repositories;

namespace Market.Infrastructure;

/// <summary>
/// Emulates <c>OrderExecutionEngineService</c> for backtests.
/// </summary>
/// <remarks>
/// <para>
/// Does not use external infrastructure (BackgroundService, T-Invest API,
/// Channels, Redis). Takes a <see cref="PairTradingSignal"/> as input and
/// returns a set of executed <see cref="MyTrade"/> as output. The model is
/// deterministic: the same signal and order book always produce the same
/// result.
/// </para>
/// <para>
/// The order is executed as a market order across the order book levels: a buy
/// goes through <see cref="OrderBookDepth.Asks"/>, a sell through
/// <see cref="OrderBookDepth.Bids"/>. Level sizes are expressed in lots, as in
/// the T-Invest order book. If the order book has insufficient liquidity, the
/// order is filled partially. A large order can be split into several trades
/// (see <see cref="BacktestExecutionOptions.MaxTradeLots"/>).
/// </para>
/// <para>
/// Executed <see cref="MyTrade.Qty"/> values are reported in pieces (units of
/// the underlying asset), matching the real execution engine: T-Invest reports
/// filled trades in pieces. The lot sizes of both legs are resolved from
/// <see cref="IStaticDataProvider"/> by the asset identifiers of the signal's
/// order books, so signals from strategies with different instruments can be
/// executed by the same emulator.
/// </para>
/// <para>
/// Slippage is included in the trade price, while commission goes into the
/// separate <see cref="MyTrade.Commission"/> field: this way <see cref="Portfolio"/>
/// and <see cref="Position"/> account for it as a separate cash expense without
/// distorting the execution price.
/// </para>
/// </remarks>
public sealed class BacktestOrderExecution
{
    private readonly IStaticDataProvider _staticDataProvider;
    private readonly BacktestExecutionOptions _options;
    private readonly decimal _buyPriceFactor;
    private readonly decimal _sellPriceFactor;
    private readonly decimal _commissionRate;

    /// <summary>
    /// Creates an emulator without slippage and commission.
    /// </summary>
    /// <param name="staticDataProvider">Provider used to resolve asset lot sizes.</param>
    public BacktestOrderExecution(IStaticDataProvider staticDataProvider)
        : this(staticDataProvider, new BacktestExecutionOptions())
    {
    }

    /// <summary>
    /// Creates an emulator with the specified costs.
    /// </summary>
    /// <param name="staticDataProvider">Provider used to resolve asset lot sizes.</param>
    /// <param name="slippagePercent">Slippage in percent (0.1 = 0.1%).</param>
    /// <param name="commissionPercent">Commission as a percentage of the trade volume (0.05 = 0.05%).</param>
    public BacktestOrderExecution(
        IStaticDataProvider staticDataProvider,
        double slippagePercent,
        double commissionPercent)
        : this(staticDataProvider, new BacktestExecutionOptions
        {
            SlippagePercent = slippagePercent,
            CommissionPercent = commissionPercent,
        })
    {
    }

    /// <summary>
    /// Creates an emulator with the full execution configuration.
    /// </summary>
    /// <param name="staticDataProvider">Provider used to resolve asset lot sizes.</param>
    /// <param name="options">Execution settings.</param>
    public BacktestOrderExecution(
        IStaticDataProvider staticDataProvider,
        BacktestExecutionOptions options)
    {
        ArgumentNullException.ThrowIfNull(staticDataProvider);
        ArgumentNullException.ThrowIfNull(options);

        ValidatePercent(options.SlippagePercent, nameof(options.SlippagePercent));
        ValidatePercent(options.CommissionPercent, nameof(options.CommissionPercent));

        if (options.MaxTradeLots < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.MaxTradeLots,
                $"{nameof(options.MaxTradeLots)} must be non-negative.");
        }

        if (!double.IsFinite(options.MaxLevelParticipation)
            || options.MaxLevelParticipation <= 0.0
            || options.MaxLevelParticipation > 1.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.MaxLevelParticipation,
                $"{nameof(options.MaxLevelParticipation)} must be in the (0, 1] interval.");
        }

        _staticDataProvider = staticDataProvider;
        _options = options;

        var slippage = options.SlippagePercent / 100.0;

        _buyPriceFactor = (decimal)(1.0 + slippage);
        _sellPriceFactor = (decimal)(1.0 - slippage);
        _commissionRate = (decimal)(options.CommissionPercent / 100.0);
    }

    /// <summary>
    /// Executes a trading signal and returns the list of actual trades.
    /// </summary>
    /// <remarks>
    /// Each leg is executed independently against its own order book. An empty or
    /// one-sided order book on the required side means no execution.
    /// </remarks>
    public MyTrade[] Execute(PairTradingSignal signal)
    {
        ArgumentNullException.ThrowIfNull(signal);

        var lotSizeX = _staticDataProvider.GetLotSize(signal.BookX.AssetId);
        var lotSizeY = _staticDataProvider.GetLotSize(signal.BookY.AssetId);

        var trades = new List<MyTrade>();
        FillLeg(signal.StrategyId, signal.XQtyLots, lotSizeX, signal.BookX, trades);
        FillLeg(signal.StrategyId, signal.YQtyLots, lotSizeY, signal.BookY, trades);

        return [.. trades];
    }

    private void FillLeg(
        Guid strategyId,
        int qtyLots,
        decimal lotSize,
        OrderBookDepth book,
        List<MyTrade> trades)
    {
        if (qtyLots == 0 || book is null)
        {
            return;
        }

        // A positive quantity is a buy (walks the ask), a negative one is a sell (walks the bid).
        var direction = Math.Sign(qtyLots);
        var levels = direction > 0 ? book.Asks : book.Bids;

        if (levels is not { Length: > 0 })
        {
            return;
        }

        var remainingLots = Math.Abs((decimal)qtyLots);
        var orderId = BuildOrderId(strategyId, book, direction);
        var tradeIndex = 0;

        foreach (var level in levels)
        {
            if (remainingLots <= 0)
            {
                break;
            }

            if (!IsTradable(level))
            {
                continue;
            }

            // Trades are executed in whole lots, so the available volume is rounded down.
            var availableLots = decimal.Floor((decimal)level.Size * (decimal)_options.MaxLevelParticipation);

            if (availableLots <= 0)
            {
                continue;
            }

            var fillLots = Math.Min(remainingLots, availableLots);
            var price = (decimal)level.Price * (direction > 0 ? _buyPriceFactor : _sellPriceFactor);

            // Split the execution of a level into several trades if a limit is set.
            while (fillLots > 0)
            {
                var chunkLots = _options.MaxTradeLots > 0
                    ? Math.Min(fillLots, _options.MaxTradeLots)
                    : fillLots;

                // A signal is sized in lots, while a real trade is reported in pieces.
                var signedQty = direction * chunkLots * lotSize;

                trades.Add(new MyTrade
                {
                    StrategyId = strategyId,
                    OrderId = orderId,
                    TradeId = $"{orderId}-{tradeIndex}",
                    AssetId = book.AssetId,
                    Timestamp = book.Timestamp,
                    Qty = signedQty,
                    Price = price,
                    // Commission is taken from the actual volume at the execution price.
                    Commission = Math.Abs(signedQty) * price * _commissionRate,
                });

                fillLots -= chunkLots;
                remainingLots -= chunkLots;
                tradeIndex++;
            }
        }
    }

    private static bool IsTradable(OrderBookLevel level)
        => double.IsFinite(level.Price)
            && level.Price > 0.0
            && double.IsFinite(level.Size)
            && level.Size > 0.0;

    private static string BuildOrderId(Guid strategyId, OrderBookDepth book, int direction)
        => $"bt-{strategyId:N}-{book.Timestamp.Ticks}-{book.AssetId}-{(direction > 0 ? "B" : "S")}";

    private static void ValidatePercent(double value, string paramName)
    {
        if (!double.IsFinite(value) || value < 0.0 || value >= 100.0)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                value,
                "Percent must be in the [0, 100) interval.");
        }
    }
}

/// <summary>
/// Execution emulation settings for <see cref="BacktestOrderExecution"/>.
/// </summary>
public sealed record BacktestExecutionOptions
{
    /// <summary>
    /// Slippage in percent (0.1 = 0.1%). Applied to the price of each
    /// level: a buy becomes more expensive, a sell becomes cheaper.
    /// </summary>
    public double SlippagePercent { get; init; }

    /// <summary>
    /// Commission as a percentage of the trade volume (0.05 = 0.05%). Recorded in
    /// <see cref="MyTrade.Commission"/> and reduces the portfolio cash flow.
    /// </summary>
    public double CommissionPercent { get; init; }

    /// <summary>
    /// Maximum volume of a single trade in lots. <c>0</c> — do not split
    /// the execution of a level. For example, <c>1</c> gives one trade per lot.
    /// </summary>
    public int MaxTradeLots { get; init; }

    /// <summary>
    /// Share of the available level volume that the order can take, in the
    /// <c>(0, 1]</c> interval. A value below one emulates partial
    /// execution due to competition for liquidity.
    /// </summary>
    public double MaxLevelParticipation { get; init; } = 1.0;
}
