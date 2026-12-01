using Tinkoff.InvestApi.V1;

namespace Market.Gateways.Tinvest.Helpers;

public static class PostOrderFactory
{
    public static PostOrderRequest CreatePostOrder(string accountId, Core.OrderProcessing.PostOrderRequest request)
        => new PostOrderRequest
        {
            AccountId = accountId,
            OrderId = request.RequestId.ToString(),
            InstrumentId = request.Asset.ExternalId,
            Quantity = Math.Abs(request.QtyLots),
            Price = request.Price,
            Direction = request.QtyLots > 0 ? OrderDirection.Buy : OrderDirection.Sell,
            OrderType = request.Price == decimal.Zero ? OrderType.Market : OrderType.Limit,
            TimeInForce = TimeInForceType.TimeInForceUnspecified,
            PriceType = PriceType.Unspecified,
            ConfirmMarginTrade = false,
        };
}
