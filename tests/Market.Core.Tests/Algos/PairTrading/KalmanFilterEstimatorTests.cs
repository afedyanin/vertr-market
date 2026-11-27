using Market.Core.Algos.Common;

namespace Market.Core.Tests.Algos.PairTrading;

public class KalmanFilterEstimatorTests
{
    [Test]
    public void KalmanFilterEstimatorSample()
    {
        // Simulate prices of two cointegrated assets (e.g. BTC and ETH)
        // AssetY is on average 1.5 times more expensive than AssetX + noise
        double[] assetX = { 100, 101, 100, 102, 104, 103, 105, 106, 104, 105 };
        double[] assetY = { 150, 152, 149, 153, 155, 156, 158, 159, 155, 157 };

        // Initialize the Kalman filter for beta estimation
        // Initial assumption: Beta = 1.0, error covariance = 1.0
        var kalman = new KalmanFilterEstimator(initialBeta: 1.0, initialErrorCovariance: 1.0);

        Console.WriteLine("Step\tPrice X\tPrice Y\t Beta\t Spread");
        Console.WriteLine("-----------------------------------");

        for (int i = 0; i < assetX.Length; i++)
        {
            double x = assetX[i];
            double y = assetY[i];

            // Update the filter with the current prices and get the new beta
            kalman.Update(x, y);

            // Calculate the current spread: Y - Beta * X
            double spread = y - (kalman.Beta * x);

            Console.WriteLine($"{i + 1}\t{x:F1}\t{y:F1}\t{kalman.Beta:F4}\t{spread:F4}");
        }
    }

    [TestCase(270 * 100, 28189)]
    [TestCase(28189, 270 * 100)]
    [TestCase(26189, 29900)]
    public void KalmanFilterEstimatorStep(double x, double y)
    {
        var kalman = new KalmanFilterEstimator(initialBeta: 1.0, initialErrorCovariance: 1.0);

        Console.WriteLine("Price X\tPrice Y\t Beta\t Spread");
        Console.WriteLine("-----------------------------------");

        // Update the filter with the current prices and get the new beta
        kalman.Update(x, y);

        // Calculate the current spread: Y - Beta * X
        double spread = y - (kalman.Beta * x);

        Console.WriteLine($"{x:F1}\t{y:F1}\t{kalman.Beta:F4}\t{spread:F8}");
    }
}
