using System.Text.Json;
using Market.Core.Algos;
using Market.Core.Algos.PairTrading;
using Market.Infrastructure.FileStore;

namespace Market.Infrastructure.Tests.FileStore;

public class AlgoMetadataLoaderTests
{
    private const string KalmanBasicJson = """
        {
          "strategyId": "3fa85f64-5717-4562-b3fc-2c963f66afa8",
          "assetX": 1,
          "assetY": 5,
          "algoType": "KalmanFilterBasicStrategy",
          "algoParams": {
            "Delta": 0.0001,
            "EntryThreshold": 2.0,
            "ExitThreshold": 0.5,
            "WarmupTicks": 50
          }
        }
        """;

    [Test]
    public void ParseJson_ValidMetadata_ReturnsFields()
    {
        var metadata = AlgoMetadataLoader.ParseJson(KalmanBasicJson);

        Assert.Multiple(() =>
        {
            Assert.That(metadata.StrategyId, Is.EqualTo(Guid.Parse("3fa85f64-5717-4562-b3fc-2c963f66afa8")));
            Assert.That(metadata.AssetX, Is.EqualTo(1));
            Assert.That(metadata.AssetY, Is.EqualTo(5));
            Assert.That(metadata.AlgoType, Is.EqualTo("KalmanFilterBasicStrategy"));
            Assert.That(metadata.GetDouble("EntryThreshold", 0.0), Is.EqualTo(2.0));
            Assert.That(metadata.GetDouble("Delta", 0.0), Is.EqualTo(0.0001));
        });
    }

    [Test]
    public void ParseJson_AlgoParamsOmitted_ReturnsEmptyDictionary()
    {
        const string json = """
            {
              "strategyId": "3fa85f64-5717-4562-b3fc-2c963f66afa8",
              "assetX": 1,
              "assetY": 5,
              "algoType": "KalmanFilterBasicStrategy"
            }
            """;

        var metadata = AlgoMetadataLoader.ParseJson(json);

        Assert.That(metadata.AlgoParams, Is.Empty);
    }

    [Test]
    public void ParseJson_TimeParams_Parsed()
    {
        const string json = """
            {
              "strategyId": "3fa85f64-5717-4562-b3fc-2c963f66afa8",
              "assetX": 1,
              "assetY": 5,
              "algoType": "KalmanFilterBasicStrategy",
              "algoParams": {
                "From": "09:00",
                "To": "18:30:15"
              }
            }
            """;

        var metadata = AlgoMetadataLoader.ParseJson(json);

        Assert.Multiple(() =>
        {
            Assert.That(metadata.GetOptionalTime("From"), Is.EqualTo(new TimeOnly(9, 0)));
            Assert.That(metadata.GetOptionalTime("To"), Is.EqualTo(new TimeOnly(18, 30, 15)));
        });
    }

    [Test]
    public void Serialize_AlgoParams_RoundTripsNumbersAndTimes()
    {
        const string json = """
            {
              "strategyId": "3fa85f64-5717-4562-b3fc-2c963f66afa8",
              "assetX": 1,
              "assetY": 5,
              "algoType": "KalmanFilterBasicStrategy",
              "algoParams": {
                "EntryThreshold": 2.0,
                "WarmupTicks": 50,
                "From": "09:00"
              }
            }
            """;

        var metadata = AlgoMetadataLoader.ParseJson(json);
        var serialized = JsonSerializer.Serialize(metadata);

        var roundTripped = AlgoMetadataLoader.ParseJson(serialized);

        Assert.Multiple(() =>
        {
            Assert.That(roundTripped.GetDouble("EntryThreshold", 0.0), Is.EqualTo(2.0));
            Assert.That(roundTripped.GetInt("WarmupTicks", 0, 0), Is.EqualTo(50));
            Assert.That(roundTripped.GetOptionalTime("From"), Is.EqualTo(new TimeOnly(9, 0)));
        });
    }

    [Test]
    public void ParseJson_PropertyNamesAreCaseInsensitive()
    {
        const string json = """
            {
              "STRATEGYID": "3fa85f64-5717-4562-b3fc-2c963f66afa8",
              "AssetX": 1,
              "ASSETY": 5,
              "AlgoType": "KalmanFilterBasicStrategy",
              "AlgoParams": { "EntryThreshold": 2.0, "ExitThreshold": 0.5 }
            }
            """;

        var metadata = AlgoMetadataLoader.ParseJson(json);

        Assert.Multiple(() =>
        {
            Assert.That(metadata.AssetX, Is.EqualTo(1));
            Assert.That(metadata.AssetY, Is.EqualTo(5));
            Assert.That(metadata.AlgoType, Is.EqualTo("KalmanFilterBasicStrategy"));
        });
    }

    [Test]
    public void ParseJson_InvalidJson_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            _ = AlgoMetadataLoader.ParseJson("{ not json"));
    }

    [Test]
    public void ParseJson_MissingAlgoType_Throws()
    {
        const string json = """
            {
              "strategyId": "3fa85f64-5717-4562-b3fc-2c963f66afa8",
              "assetX": 1,
              "assetY": 5
            }
            """;

        Assert.Throws<InvalidOperationException>(() =>
            _ = AlgoMetadataLoader.ParseJson(json));
    }

    [Test]
    public void ParseJson_EmptyStrategyId_Throws()
    {
        const string json = """
            {
              "assetX": 1,
              "assetY": 5,
              "algoType": "KalmanFilterBasicStrategy"
            }
            """;

        Assert.Throws<InvalidOperationException>(() =>
            _ = AlgoMetadataLoader.ParseJson(json));
    }

    [Test]
    public void ParseJson_SameAssets_Throws()
    {
        const string json = """
            {
              "strategyId": "3fa85f64-5717-4562-b3fc-2c963f66afa8",
              "assetX": 5,
              "assetY": 5,
              "algoType": "KalmanFilterBasicStrategy"
            }
            """;

        Assert.Throws<InvalidOperationException>(() =>
            _ = AlgoMetadataLoader.ParseJson(json));
    }

    [Test]
    public void CreateStrategy_KalmanBasic_ReturnsExpectedType()
    {
        var metadata = AlgoMetadataLoader.ParseJson(KalmanBasicJson);

        var strategy = AlgoFactory.Create(metadata);

        Assert.That(strategy, Is.InstanceOf<KalmanFilterBasicStrategy>());
    }

    [Test]
    public void CreateStrategy_RemovedRandomPairStrategy_ThrowsNotImplemented()
    {
        const string json = """
            {
              "strategyId": "3fa85f64-5717-4562-b3fc-2c963f66afa8",
              "assetX": 1,
              "assetY": 5,
              "algoType": "RandomPairTradingStrategy"
            }
            """;

        var metadata = AlgoMetadataLoader.ParseJson(json);

        Assert.Throws<NotImplementedException>(
            () => AlgoFactory.Create(metadata));
    }

    [Test]
    public void CreateStrategy_UnknownAlgoType_ThrowsError()
    {
        const string json = """
            {
              "strategyId": "3fa85f64-5717-4562-b3fc-2c963f66afa8",
              "assetX": 1,
              "assetY": 5,
              "algoType": "UnknownAlgo"
            }
            """;

        var metadata = AlgoMetadataLoader.ParseJson(json);

        var exception = Assert.Throws<NotImplementedException>(
            () => AlgoFactory.Create(metadata));

        Assert.That(exception!.Message, Does.Contain("UnknownAlgo"));
    }

    [TestCase("EntryThreshold", "0")]
    [TestCase("ExitThreshold", "2.0")]
    [TestCase("WarmupTicks", "-1")]
    [TestCase("WarmupTicks", "1.5")]
    [TestCase("Delta", "0")]
    [TestCase("Delta", "1")]
    [TestCase("ObsNoise", "0")]
    [TestCase("PriceRatio", "0")]
    public void CreateStrategy_InvalidConstructorParameters_ThrowsArgumentOutOfRange(string key, string value)
    {
        var json = CreateMetadataWithParam(key, value);
        var metadata = AlgoMetadataLoader.ParseJson(json);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => AlgoFactory.Create(metadata));
    }

    [Test]
    public void Load_MissingFile_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            _ = AlgoMetadataLoader.Load(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json")));
    }

    [Test]
    public void Load_ExistingFile_ReturnsMetadata()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");

        try
        {
            File.WriteAllText(path, KalmanBasicJson);

            var metadata = AlgoMetadataLoader.Load(path);

            Assert.Multiple(() =>
            {
                Assert.That(metadata.AlgoType, Is.EqualTo("KalmanFilterBasicStrategy"));
                Assert.That(metadata.AssetX, Is.EqualTo(1));
                Assert.That(metadata.AssetY, Is.EqualTo(5));
            });
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string CreateMetadataWithParam(string key, string value) => $$"""
        {
          "strategyId": "3fa85f64-5717-4562-b3fc-2c963f66afa8",
          "assetX": 1,
          "assetY": 5,
          "algoType": "KalmanFilterBasicStrategy",
          "algoParams": {
            "{{key}}": {{value}}
          }
        }
        """;
}
