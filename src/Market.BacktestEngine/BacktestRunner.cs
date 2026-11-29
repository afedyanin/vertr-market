using Market.Core.Models;
using Market.Core.Repositories;
using Market.Infrastructure;

namespace Market.BacktestEngine;

/// <summary>
/// Offline execution of strategy signals against historical order books.
/// </summary>
/// <remarks>
/// Mirrors the approach used in <c>KalmanFilterBasicStrategyTestsBack</c>:
/// signals are sized in lots, executed trades and portfolio positions are in
/// pieces, and the actual position is returned to the strategy through
/// <see cref="IPositionReconcilable"/>. At the end, open positions are closed
/// at the last usable order book.
/// </remarks>
public static class BacktestRunner
{
    public static async Task<BacktestRunResult> RunAsync(
        BacktestRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var algo = request.Algo
            ?? throw new ArgumentNullException(nameof(request), "Algo must be specified.");

        var portfolio = new Portfolio { StrategyId = algo.StrategyId };
        var execution = new BacktestOrderExecution(
            request.StaticDataProvider,
            request.ExecutionOptions);

        OrderBookDepth? lastValidBookX = null;
        OrderBookDepth? lastValidBookY = null;
        var processedBooks = 0;
        var signalCount = 0;

        await foreach (var book in request.Books.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (!IsInRange(book.Timestamp, request.FromUtc, request.ToUtc))
            {
                continue;
            }

            processedBooks++;

            if (book.AssetId == algo.AssetX && IsUsable(book))
            {
                lastValidBookX = book;
            }
            else if (book.AssetId == algo.AssetY && IsUsable(book))
            {
                lastValidBookY = book;
            }

            var signal = algo.ProcessBook(book);

            if (signal is null)
            {
                continue;
            }

            signalCount++;
            Apply(portfolio, execution.Execute(signal));
            ReconcilePosition(algo, portfolio);
        }

        var liquidationTrades = CloseOpenPositions(
            algo,
            portfolio,
            request.StaticDataProvider,
            request.ExecutionOptions,
            lastValidBookX,
            lastValidBookY);

        Apply(portfolio, liquidationTrades);
        ReconcilePosition(algo, portfolio);

        return new BacktestRunResult(
            portfolio,
            processedBooks,
            signalCount,
            portfolio.Trades.Length,
            liquidationTrades.Length);
    }

    private static MyTrade[] CloseOpenPositions(
        IPairTradingAlgo algo,
        Portfolio portfolio,
        IStaticDataProvider staticDataProvider,
        BacktestExecutionOptions options,
        OrderBookDepth? lastBookX,
        OrderBookDepth? lastBookY)
    {
        var xQtyLots = -ToLots(
            portfolio.Get(algo.AssetX)?.Quantity ?? 0m,
            staticDataProvider.GetLotSize(algo.AssetX));
        var yQtyLots = -ToLots(
            portfolio.Get(algo.AssetY)?.Quantity ?? 0m,
            staticDataProvider.GetLotSize(algo.AssetY));

        if (xQtyLots == 0 && yQtyLots == 0)
        {
            return [];
        }

        if (lastBookX is null || lastBookY is null)
        {
            throw new BacktestConfigurationException(
                "Failed to close open positions: no last usable order book is available.");
        }

        // For liquidation we keep the costs and splitting, but remove the
        // level share limit so that the position is closed completely.
        var liquidationOptions = new BacktestExecutionOptions
        {
            SlippagePercent = options.SlippagePercent,
            CommissionPercent = options.CommissionPercent,
            MaxTradeLots = options.MaxTradeLots,
        };

        var liquidation = new PairTradingSignal
        {
            StrategyId = algo.StrategyId,
            BookX = MarketBookForLiquidation(lastBookX, xQtyLots),
            BookY = MarketBookForLiquidation(lastBookY, yQtyLots),
            XQtyLots = xQtyLots,
            YQtyLots = yQtyLots,
        };

        return new BacktestOrderExecution(staticDataProvider, liquidationOptions)
            .Execute(liquidation);
    }

    private static OrderBookDepth MarketBookForLiquidation(OrderBookDepth book, int requiredLots)
    {
        var size = (double)Math.Max(1m, Math.Abs((decimal)requiredLots));
        var bid = book.BestBid;
        var ask = book.BestAsk;

        if (bid is not > 0 || ask is not > 0)
        {
            throw new BacktestConfigurationException(
                $"Failed to close the position for asset {book.AssetId}: the last order book has no prices.");
        }

        return new OrderBookDepth(
            book.Timestamp,
            book.AssetId,
            [new OrderBookLevel(bid.Value, size)],
            [new OrderBookLevel(ask.Value, size)]);
    }

    private static void Apply(Portfolio portfolio, IEnumerable<MyTrade> trades)
    {
        foreach (var trade in trades)
        {
            portfolio.Update(trade);
        }
    }

    private static void ReconcilePosition(IPairTradingAlgo algo, Portfolio portfolio)
    {
        if (algo is not IPositionReconcilable reconcilable)
        {
            return;
        }

        // Portfolio quantities are stored in pieces; ReconcilePosition expects pieces too.
        reconcilable.ReconcilePosition(
            portfolio.Get(algo.AssetX)?.Quantity ?? 0m,
            portfolio.Get(algo.AssetY)?.Quantity ?? 0m);
    }

    private static int ToLots(decimal pieces, int lotSize)
        => decimal.ToInt32(decimal.Round(pieces / lotSize, 0, MidpointRounding.ToZero));

    private static bool IsUsable(OrderBookDepth book)
        => book.IsValid && book.BestBid is > 0 && book.BestAsk is > 0;

    private static bool IsInRange(DateTime timestamp, DateTime? fromUtc, DateTime? toUtc)
    {
        var utc = ToUtc(timestamp);
        return (fromUtc is null || utc >= fromUtc.Value)
            && (toUtc is null || utc <= toUtc.Value);
    }

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
