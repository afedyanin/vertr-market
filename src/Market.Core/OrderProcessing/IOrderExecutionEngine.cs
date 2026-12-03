using Market.Core.Models;

namespace Market.Core.OrderProcessing;

public interface IOrderExecutionEngine
{
    public Task<PostOrderResponse> PostOrderAsync(PostOrderRequest postRequest, CancellationToken cancellationToken);
    public void PublishTrades(IEnumerable<MyTrade> trades);

    public (Guid? strategyId, long? signalId) GetCorrelationData(string orderId);
}
