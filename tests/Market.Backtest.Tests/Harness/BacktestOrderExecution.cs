using Market.Core.Models;
using Market.Core.OrderProcessing;
using Market.Core.Repositories;

namespace Market.Backtest.Tests.Harness;

public class BacktestOrderExecution
{
    private readonly BacktestExecutionOptions _executionOptions;
    private readonly decimal _buyPriceFactor;
    private readonly decimal _sellPriceFactor;
    private readonly decimal _commissionRate;

    public BacktestOrderExecution(BacktestExecutionOptions executionOptions)
    {
        _executionOptions = executionOptions;

        var slippage = _executionOptions.SlippagePercent / 100.0;
        _buyPriceFactor = (decimal)(1.0 + slippage);
        _sellPriceFactor = (decimal)(1.0 - slippage);

        _commissionRate = (decimal)(_executionOptions.CommissionPercent / 100.0);
    }

    public (IEnumerable<MyTrade> trades, CommissionEntry commission) Execute(
        PairTradingSignal signal,
        PostOrderRequest postRequest,
        IStaticDataProvider staticDataProvider)
    {
        var assetId = postRequest.Asset.Id;
        var book = assetId == signal.BookX.AssetId ? signal.BookX : signal.BookY;
        var asset = staticDataProvider.GetByAssetId(assetId) ??
            throw new InvalidOperationException($"Cannot find asset by Id={assetId}");

        var trades = FillTrades(postRequest, book, asset.LotSize);
        var commissionValue = Math.Abs(trades.Sum(t => t.Price * t.Qty) * _commissionRate);

        var entry = new CommissionEntry
        {
            AssetId = postRequest.Asset.Id,
            StrategyId = postRequest.StrategyId,
            Value = commissionValue
        };

        return (trades, entry);
    }

    private IEnumerable<MyTrade> FillTrades(PostOrderRequest postRequest, OrderBookDepth book, int lotSize)
    {
        var result = new List<MyTrade>();

        var qtyLots = postRequest.QtyLots;

        if (qtyLots == 0 || book is null)
        {
            return result;
        }

        // Positive quantity is a buy (walk the asks), negative is a sell (walk the bids).
        var direction = Math.Sign(qtyLots);
        var levels = direction > 0 ? book.Asks : book.Bids;

        if (levels is not { Length: > 0 })
        {
            return [];
        }

        var remainingQty = Math.Abs((decimal)qtyLots * lotSize);
        var tradeIndex = 0;

        foreach (var level in levels)
        {
            if (remainingQty <= 0)
            {
                break;
            }

            if (!IsTradable(level))
            {
                continue;
            }

            var availableQty = decimal.Floor((decimal)level.Size * lotSize * (decimal)_executionOptions.MaxLevelParticipation);

            if (availableQty <= 0)
            {
                continue;
            }

            var fillQty = Math.Min(remainingQty, availableQty);
            var price = (decimal)level.Price * (direction > 0 ? _buyPriceFactor : _sellPriceFactor);

            // Split the level fill into multiple trades when the limit is set.
            while (fillQty > 0)
            {
                var chunkQty = _executionOptions.MaxTradeQty > 0
                    ? Math.Min(fillQty, _executionOptions.MaxTradeQty)
                    : fillQty;
                var signedQty = direction * chunkQty;

                var orderId = Guid.NewGuid().ToString();

                result.Add(new MyTrade
                {
                    SignalSequentialId = postRequest.SignalSequentialId,
                    StrategyId = postRequest.StrategyId,
                    OrderId = orderId,
                    TradeId = $"{orderId}-{tradeIndex}",
                    AssetId = book.AssetId,
                    Timestamp = book.Timestamp,
                    Qty = signedQty,
                    Price = price,
                });

                fillQty -= chunkQty;
                remainingQty -= chunkQty;
                tradeIndex++;
            }
        }

        return result;
    }

    private static bool IsTradable(OrderBookLevel level)
          => double.IsFinite(level.Price)
              && level.Price > 0.0
              && double.IsFinite(level.Size)
              && level.Size > 0.0;
}
