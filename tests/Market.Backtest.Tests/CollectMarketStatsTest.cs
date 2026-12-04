using Market.Core.Algos.Kalman;
using Market.Infrastructure.FileStore;

namespace Market.Backtest.Tests;

[TestFixture(Explicit = true)]
public class CollectMarketStatsTest
{
    [TestCase("Data\\Books\\books_2026-11-27.bin.gz", 10, 12)]
    [Ignore("LongRunning")]
    public async Task CanCollectKalmanFilterStats(string booksFilePath, int assetX, int assetY)
    {
        var kalman = new PairKalmanFilter();
        var skipSteps = 50;
        var currentStep = 0;
        var midPriceX = 0.0;
        var priceRatio = 1.0;
        var lastTimeX = DateTime.MinValue;
        var booksSpanTimeout = TimeSpan.FromSeconds(2);
        var steps = new List<KalmanStepResult>();

        await foreach (var book in OrderBookFileReader.ReadAsync(booksFilePath))
        {
            if (!book.IsValid)
            {
                continue;
            }

            if (book.AssetId == assetX)
            {
                var currentPriceX = book.MidPrice;
                if (currentPriceX.HasValue)
                {
                    lastTimeX = book.Timestamp;
                    midPriceX = currentPriceX.Value * priceRatio;
                }

                continue;
            }

            if (book.AssetId == assetY)
            {
                var currentPriceY = book.MidPrice;

                if (!currentPriceY.HasValue)
                {
                    continue;
                }

                if (Math.Abs((book.Timestamp - lastTimeX).TotalMicroseconds) > booksSpanTimeout.TotalMicroseconds)
                {
                    continue;
                }

                var midPriceY = currentPriceY.Value;
                // Model: PriceY = Beta * PriceX + Alpha
                var stepResult = kalman.Update(midPriceY, midPriceX);
                currentStep++;

                if (currentStep > skipSteps)
                {
                    steps.Add(stepResult);
                }
            }
        }

        var betaStats = new BasicStats()
        {
            Min = steps.Min(s => s.Beta),
            Max = steps.Max(s => s.Beta),
            Mean = steps.Average(s => s.Beta),
            StdDev = StandardDeviation(steps.Select(s => s.Beta)),
        };

        var zScoreStats = new BasicStats()
        {
            Min = steps.Min(s => s.ZScore),
            Max = steps.Max(s => s.ZScore),
            Mean = steps.Average(s => s.ZScore),
            StdDev = StandardDeviation(steps.Select(s => s.ZScore)),
        };

        var spreadStats = new BasicStats()
        {
            Min = steps.Min(s => s.Spread),
            Max = steps.Max(s => s.Spread),
            Mean = steps.Average(s => s.Spread),
            StdDev = StandardDeviation(steps.Select(s => s.Spread)),
        };

        var xStats = new BasicStats()
        {
            Min = steps.Min(s => s.X),
            Max = steps.Max(s => s.X),
            Mean = steps.Average(s => s.X),
            StdDev = StandardDeviation(steps.Select(s => s.X)),
        };

        var yStats = new BasicStats()
        {
            Min = steps.Min(s => s.Y),
            Max = steps.Max(s => s.Y),
            Mean = steps.Average(s => s.Y),
            StdDev = StandardDeviation(steps.Select(s => s.Y)),
        };

        Console.WriteLine($"Total steps: {steps.Count}");
        Console.WriteLine($"X: {xStats}");
        Console.WriteLine($"Y: {yStats}");
        Console.WriteLine($"Beta: {betaStats}");
        Console.WriteLine($"Spread: {spreadStats}");
        Console.WriteLine($"ZScore: {zScoreStats}");

        Assert.Pass();
    }

    // Sample standard deviation (n - 1), matching PairKalmanFilterTests convention.
    private static double StandardDeviation(IEnumerable<double> values)
    {
        var samples = values as IReadOnlyCollection<double> ?? values.ToList();
        if (samples.Count < 2)
        {
            return 0.0;
        }

        var mean = samples.Average();
        var variance = samples.Sum(value => Math.Pow(value - mean, 2)) / (samples.Count - 1);
        return Math.Sqrt(variance);
    }

    private sealed record BasicStats
    {
        public double Min { get; init; }
        public double Max { get; init; }
        public double Mean { get; init; }
        public double StdDev { get; init; }

        public override string ToString()
        {
            return $"Min={Min:N6} Max={Max:N6} Mean={Mean:N6} StdDev={StdDev:N6}";
        }
    }
}
