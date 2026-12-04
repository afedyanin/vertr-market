using Market.Core.Algos.PairTrading;
using Market.Core.Models;

namespace Market.Core.Tests.Algos.PairTrading;

[TestFixture]
public class PairTradingAlgoBaseTests
{
    private const ushort AssetX = 1;
    private const ushort AssetY = 2;
    private const string TradingCron = "* 9-17 * * *";

    private static readonly DateTime TradingDay = new(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);
    private static readonly OrderBookLevel[] Bids = [new(100.0, 1.0)];
    private static readonly OrderBookLevel[] Asks = [new(101.0, 1.0)];

    [Test]
    public void ProcessBook_TimeBeforeSchedule_IsIgnored()
    {
        var algo = CreateAlgo();

        var signal = algo.ProcessBook(CreateBook(AssetX, At(8, 59, 59)));

        Assert.That(signal, Is.Null);
    }

    [Test]
    public void ProcessBook_TimeAfterSchedule_IsIgnored()
    {
        var algo = CreateAlgo();

        var signal = algo.ProcessBook(CreateBook(AssetX, At(18, 0, 0)));

        Assert.That(signal, Is.Null);
    }

    [Test]
    public void ProcessBook_ScheduleBoundaries_AreInclusive()
    {
        var algo = CreateAlgo();

        Assert.That(algo.ProcessBook(CreateBook(AssetX, At(9, 0, 0))), Is.Null);
        Assert.That(algo.ProcessBook(CreateBook(AssetY, At(17, 59, 59))), Is.Not.Null);
    }

    [Test]
    public void ProcessBook_SecondsWithinMatchedMinute_AreIgnored()
    {
        var algo = CreateAlgo();

        Assert.That(algo.ProcessBook(CreateBook(AssetX, At(9, 0, 30))), Is.Null);
        Assert.That(algo.ProcessBook(CreateBook(AssetY, At(9, 0, 59))), Is.Not.Null);
    }

    [Test]
    public void ProcessBook_DatePartIsIgnored_UsesCronSchedule()
    {
        var algo = CreateAlgo();

        Assert.That(
            algo.ProcessBook(CreateBook(AssetX, new DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc))),
            Is.Null);
        Assert.That(
            algo.ProcessBook(CreateBook(AssetY, new DateTime(2026, 12, 5, 17, 59, 0, DateTimeKind.Utc))),
            Is.Not.Null);
    }

    [Test]
    public void ProcessBook_BookOutsideSchedule_DoesNotReplaceLastDepth()
    {
        var algo = CreateAlgo();

        Assert.That(algo.ProcessBook(CreateBook(AssetX, At(8, 0, 0))), Is.Null);
        Assert.That(algo.ProcessBook(CreateBook(AssetY, At(9, 0, 0))), Is.Null);
    }

    [Test]
    public void ProcessBook_NoScheduleConfigured_ProcessesBook()
    {
        var algo = new StubPairTradingAlgo(CreateMetadata());

        Assert.That(algo.ProcessBook(CreateBook(AssetX, DateTime.UnixEpoch)), Is.Null);
        Assert.That(algo.ProcessBook(CreateBook(AssetY, DateTime.UnixEpoch)), Is.Not.Null);
    }

    [Test]
    public void Constructor_InvalidCron_Throws()
    {
        var metadata = CreateMetadata(AlgoMetadata.Keys.WorkingTimeCron, "not a cron expression");

        Assert.Throws<ArgumentException>(() => _ = new StubPairTradingAlgo(metadata));
    }

    private static StubPairTradingAlgo CreateAlgo()
        => new(CreateMetadata(AlgoMetadata.Keys.WorkingTimeCron, TradingCron));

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

    private static DateTime At(int hour, int minute, int second)
        => TradingDay.AddHours(hour).AddMinutes(minute).AddSeconds(second);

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
