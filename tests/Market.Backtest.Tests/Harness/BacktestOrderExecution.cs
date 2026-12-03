using Market.Core.Models;
using Market.Core.OrderProcessing;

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

    public (IEnumerable<MyTrade> trades, CommissionEntry commission) Execute(PairTradingSignal signal, PostOrderRequest postRequest)
    {
        var book = postRequest.Asset.Id == signal.BookX.AssetId ? signal.BookX : signal.BookY;
        var trades = FillTrades(postRequest, book);
        var commissionValue = Math.Abs(trades.Sum(t => t.Price * t.Qty) * _commissionRate);

        var entry = new CommissionEntry
        {
            AssetId = postRequest.Asset.Id,
            StrategyId = postRequest.StrategyId,
            Value = commissionValue
        };

        return (trades, entry);
    }

    private IEnumerable<MyTrade> FillTrades(PostOrderRequest postRequest, OrderBookDepth book)
    {
        var result = new List<MyTrade>();

        var qtyLots = postRequest.QtyLots;

        if (qtyLots == 0 || book is null)
        {
            return result;
        }

        // Положительный объём — покупка (идём по ask), отрицательный — продажа (по bid).
        var direction = Math.Sign(qtyLots);
        var levels = direction > 0 ? book.Asks : book.Bids;

        if (levels is not { Length: > 0 })
        {
            return [];
        }

        var remainingLots = Math.Abs((decimal)qtyLots);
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

            // Сделками торгуются целые лоты, поэтому доступный объём округляем вниз.
            var availableLots = decimal.Floor((decimal)level.Size * (decimal)_executionOptions.MaxLevelParticipation);

            if (availableLots <= 0)
            {
                continue;
            }

            var fillLots = Math.Min(remainingLots, availableLots);
            var price = (decimal)level.Price * (direction > 0 ? _buyPriceFactor : _sellPriceFactor);

            // Дробим исполнение уровня на несколько трейдов, если задан лимит.
            while (fillLots > 0)
            {
                var chunkLots = _executionOptions.MaxTradeLots > 0
                    ? Math.Min(fillLots, _executionOptions.MaxTradeLots)
                    : fillLots;
                var signedLots = direction * chunkLots;

                var orderId = Guid.NewGuid().ToString();

                result.Add(new MyTrade
                {
                    SignalSequentialId = postRequest.SignalSequentialId,
                    StrategyId = postRequest.StrategyId,
                    OrderId = orderId,
                    TradeId = $"{orderId}-{tradeIndex}",
                    AssetId = book.AssetId,
                    Timestamp = book.Timestamp,
                    Qty = signedLots, // TODO: Fix it
                    Price = price,
                });

                fillLots -= chunkLots;
                remainingLots -= chunkLots;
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
