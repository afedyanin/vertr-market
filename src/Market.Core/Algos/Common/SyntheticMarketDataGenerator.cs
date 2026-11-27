namespace Market.Core.Algos.Common;

public static class SyntheticMarketDataGenerator
{
    public readonly record struct PriceTick(double Y, double X, double TrueBeta, double TrueAlpha);

    /// <summary>
    /// Generates a normal distribution N(mean, stdDev) using the Box-Muller transform.
    /// </summary>
    private static double NextGaussian(Random rng, double mean = 0.0, double stdDev = 1.0)
    {
        double u1 = 1.0 - rng.NextDouble();
        double u2 = 1.0 - rng.NextDouble();
        double randStdNormal = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
        return mean + stdDev * randStdNormal;
    }

    /// <summary>
    /// 1. Stationary cointegration: Y = trueBeta * X + trueAlpha + noise.
    /// X follows geometric Brownian motion (GBM).
    /// </summary>
    public static List<PriceTick> GenerateStationaryPair(
        int steps,
        double startX = 100.0,
        double trueBeta = 1.5,
        double trueAlpha = 10.0,
        double noiseStdDev = 1.0,
        int seed = 42)
    {
        var rng = new Random(seed);
        var result = new List<PriceTick>(steps);
        double x = startX;

        for (int i = 0; i < steps; i++)
        {
            // Random walk for X (volatility ~1% per step)
            x *= Math.Exp(NextGaussian(rng, 0.0, 0.01));
            double noise = NextGaussian(rng, 0.0, noiseStdDev);
            double y = trueBeta * x + trueAlpha + noise;

            result.Add(new PriceTick(y, x, trueBeta, trueAlpha));
        }

        return result;
    }

    /// <summary>
    /// 2. Regime shift: Beta and Alpha change abruptly in the middle of the sample.
    /// </summary>
    public static List<PriceTick> GenerateRegimeShiftPair(
        int steps,
        int shiftStep,
        double beta1 = 1.2, double alpha1 = 5.0,
        double beta2 = 2.0, double alpha2 = -15.0,
        double noiseStdDev = 1.0,
        int seed = 42)
    {
        var rng = new Random(seed);
        var result = new List<PriceTick>(steps);
        double x = 100.0;

        for (int i = 0; i < steps; i++)
        {
            x *= Math.Exp(NextGaussian(rng, 0.0, 0.01));
            double beta = i < shiftStep ? beta1 : beta2;
            double alpha = i < shiftStep ? alpha1 : alpha2;
            double y = beta * x + alpha + NextGaussian(rng, 0.0, noiseStdDev);

            result.Add(new PriceTick(y, x, beta, alpha));
        }

        return result;
    }

    /// <summary>
    /// 3. Smooth parameter drift: Beta changes linearly or sinusoidally over time.
    /// </summary>
    public static List<PriceTick> GenerateDriftingBetaPair(
        int steps,
        double startBeta = 1.0,
        double endBeta = 2.5,
        double trueAlpha = 5.0,
        double noiseStdDev = 0.8,
        int seed = 42)
    {
        var rng = new Random(seed);
        var result = new List<PriceTick>(steps);
        double x = 100.0;

        for (int i = 0; i < steps; i++)
        {
            x *= Math.Exp(NextGaussian(rng, 0.0, 0.01));
            double progress = (double)i / (steps - 1);
            double currentBeta = startBeta + (endBeta - startBeta) * progress;
            double y = currentBeta * x + trueAlpha + NextGaussian(rng, 0.0, noiseStdDev);

            result.Add(new PriceTick(y, x, currentBeta, trueAlpha));
        }

        return result;
    }

    /// <summary>
    /// 4. Artificial spike (mean reversion spike): a sharp spread deviation to test the Z-score.
    /// </summary>
    public static List<PriceTick> GenerateWithOutlierSpike(
        int steps,
        int spikeStep,
        double spikeMagnitude,
        double trueBeta = 1.5,
        double trueAlpha = 0.0,
        double noiseStdDev = 1.0,
        int seed = 42)
    {
        var data = GenerateStationaryPair(steps, 100.0, trueBeta, trueAlpha, noiseStdDev, seed);
        var target = data[spikeStep];

        // Add an artificial shock to the Y price at a single step
        data[spikeStep] = target with { Y = target.Y + spikeMagnitude };
        return data;
    }

    /// <summary>
    /// 5. Cointegration breakdown (divergence): after a certain step, Y moves into an independent trend.
    /// </summary>
    public static List<PriceTick> GenerateDivergingPair(
        int steps,
        int divergeStep,
        double trueBeta = 1.5,
        double trueAlpha = 0.0,
        int seed = 42)
    {
        var rng = new Random(seed);
        var result = new List<PriceTick>(steps);
        double x = 100.0;
        double divergence = 0.0;

        for (int i = 0; i < steps; i++)
        {
            x *= Math.Exp(NextGaussian(rng, 0.0, 0.01));
            if (i >= divergeStep)
            {
                // Accumulation of a one-way trend (pair divergence)
                divergence += 1.5;
            }

            double y = trueBeta * x + trueAlpha + divergence + NextGaussian(rng, 0.0, 1.0);
            result.Add(new PriceTick(y, x, trueBeta, trueAlpha));
        }

        return result;
    }
}
