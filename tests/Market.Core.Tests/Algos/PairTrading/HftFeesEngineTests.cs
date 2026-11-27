using Market.Core.Algos.PairTrading;
using Market.Core.Models;

namespace Market.Core.Tests.Algos.PairTrading;

public class HftFeesEngineTests
{
    [Test]
    public void HftFeesEngineSample()
    {
        // Commission settings: for example, 0.04% (0.0004) for Asset X and 0.05% (0.0005) for Asset Y
        double feeRateX = 0.0004;
        double feeRateY = 0.0005;
        double tradeVolumeY = 5.0;

        var engine = new HftFeesEngine(initialBeta: 1.5, tradeVolumeY: tradeVolumeY, feeRateX: feeRateX, feeRateY: feeRateY);

        // X order book (Price, Size)
        var orderBookX = new OrderBookDepth(
            DateTime.UtcNow,
            1,
            bids: [new(100.0, 10.0)],
            asks: [new(100.1, 10.0)]
        );

        // Y order book: simulate a situation where the spread has widened (high Z-score),
        // but because of commissions the algorithm must ignore this entry
        var orderBookY = new OrderBookDepth(
            DateTime.UtcNow,
            2,
            bids: [new(151.2, 10.0)],
            asks: [new(151.5, 10.0)]
        );

        var r = engine.ProcessSecond(orderBookX, orderBookY);

        Console.WriteLine($"Raw Z-Score Sell (without commissions): {r.RawZScoreSell:F2}");
        Console.WriteLine($"Adjusted Z-Score Sell (with commissions): {r.ZScoreSellWithFees:F2}");
        Console.WriteLine($"Total commissions per round trip (in Y units): {r.TotalFeesInY:F4}");
        Console.WriteLine($"Signal: {r.Signal}");
    }
}
