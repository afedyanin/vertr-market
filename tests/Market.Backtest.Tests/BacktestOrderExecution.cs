using Market.Core.Models;
using Market.Core.OrderProcessing;

namespace Market.Backtest.Tests;

public class BacktestOrderExecution : IOrderExecutionEngine
{
    public Guid? GetStrategyId(string orderId)
    {
        throw new NotImplementedException();
    }

    public Task<PostOrderResponse> PostOrderAsync(PostOrderRequest postRequest, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }

    public void PublishTrades(IEnumerable<MyTrade> trades)
    {
        throw new NotImplementedException();
    }
}
