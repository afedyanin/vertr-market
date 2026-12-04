using Market.Core.Algos.PairTrading;
using Market.Core.Models;

namespace Market.Core.Tests.Algos.PairTrading;

[TestFixture]
public class PairTradingAlgoBaseTests
{
    private const ushort AssetX = 1;
    private const ushort AssetY = 2;

    private static readonly TimeOnly From = new(9, 0);
    private static readonly TimeOnly To = new(18, 0);
    private static readonly DateTime TradingDay = new(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);
    private static readonly OrderBookLevel[] Bids = [new(100.0, 1.0)];
    private static readonly OrderBookLevel[] Asks = [new(101.0, 1.0)];

    [Test]
    public void ProcessBook_TimeBeforeFrom_IsIgnored()
    {
        var algo = CreateAlgo();

        var signal = algo.ProcessBook(CreateBook(AssetX, At(From).AddSeconds(-1)));

        Assert.That(signal, Is.Null);
    }

    [Test]
    public void ProcessBook_TimeAfterTo_IsIgnored()
    {
        var algo = CreateAlgo();

        var signal = algo.ProcessBook(CreateBook(AssetX, At(To).AddSeconds(1)));

        Assert.That(signal, Is.Null);
    }

    [Test]
    public void ProcessBook_BoundariesAreInclusive()
    {
        var algo = CreateAlgo();

        Assert.That(algo.ProcessBook(CreateBook(AssetX, At(From))), Is.Null);
        Assert.That(algo.ProcessBook(CreateBook(AssetY, At(To))), Is.Not.Null);
    }

    [Test]
    public void ProcessBook_BookOutsideRange_DoesNotReplaceLastDepth()
    {
        var algo = CreateAlgo();

        Assert.That(algo.ProcessBook(CreateBook(AssetX, At(From).AddHours(-1))), Is.Null);
        Assert.That(algo.ProcessBook(CreateBook(AssetY, At(From))), Is.Null);
    }

    [Test]
    public void ProcessBook_DatePartIsIgnored_UsesTimeOfDay()
    {
        var algo = CreateAlgo();

        Assert.That(
            algo.ProcessBook(CreateBook(AssetX, new DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc))),
            Is.Null);
        Assert.That(
            algo.ProcessBook(CreateBook(AssetY, new DateTime(2026, 12, 5, 18, 0, 0, DateTimeKind.Utc))),
            Is.Not.Null);
    }

    [Test]
    public void ProcessBook_NoRangeConfigured_ProcessesBook()
    {
        var algo = new StubPairTradingAlgo(CreateMetadata());

        Assert.That(algo.ProcessBook(CreateBook(AssetX, DateTime.UnixEpoch)), Is.Null);
        Assert.That(algo.ProcessBook(CreateBook(AssetY, DateTime.UnixEpoch)), Is.Not.Null);
    }

    [Test]
    public void Constructor_FromLaterThanTo_Throws()
    {
        var metadata = CreateMetadata(
            AlgoMetadata.Keys.From, "19:00",
            AlgoMetadata.Keys.To, "18:00");

        Assert.Throws<ArgumentException>(() => _ = new StubPairTradingAlgo(metadata));
    }

    private static StubPairTradingAlgo CreateAlgo()
        => new(CreateMetadata(
            AlgoMetadata.Keys.From, "09:00",
            AlgoMetadata.Keys.To, "18:00"));

    private static AlgoMetadata CreateMetadata(params string[] keyValuePairs)
    {
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal);

        for (var i = 0; i < keyValuePairs.Length; i += 2)
        {
            parameters[keyValuePairs[i]] = keyValuePairs[i + 1];
        }

        return new AlgoMetadata
        {
            StrategyId = Guid.NewGuid(),
            AssetX = AssetX,
            AssetY = AssetY,
            AlgoType = nameof(StubPairTradingAlgo),
            AlgoParams = parameters,
        };
    }

    private static DateTime At(TimeOnly time)
        => TradingDay.Add(time.ToTimeSpan());

    private static OrderBookDepth CreateBook(ushort assetId, DateTime timestamp)
        => new(timestamp, assetId, Bids, Asks);

    private sealed class StubPairTradingAlgo : PairTradingAlgoBase
    {
        public StubPairTradingAlgo(AlgoMetadata metadata)
            : base(metadata)
        {
        }

        protected override PairTradingSignal? ProcessTickX()
            => null;

        protected override PairTradingSignal? ProcessTickY()
        {
            if (_lastDepthX is null || _lastDepthY is null)
            {
                return null;
            }

            return new PairTradingSignal
            {
                StrategyId = StrategyId,
                BookX = _lastDepthX,
                BookY = _lastDepthY,
                Timestamp = _lastDepthY.Timestamp,
            };
        }
    }
}
