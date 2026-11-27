namespace Market.Core.Algos.Common;

/// <summary>
/// Lightweight Kalman filter for tracking dynamic beta (the ratio of Y to X)
/// </summary>
public class KalmanFilterEstimator
{
    private readonly double _q; // Process volatility (how fast beta can change)
    private readonly double _r; // Measurement volatility (market noise in the spread)

    public double Beta { get; private set; }
    public double P { get; private set; }
    public double H { get; private set; }
    public double S { get; private set; }
    public double K { get; private set; }
    public double Spread { get; private set; }
    public double Sigma { get; private set; }
    public double ZScore => Sigma > 0 ? Spread / Sigma : 0;

    public KalmanFilterEstimator(
        double initialBeta = 1.0,
        double initialErrorCovariance = 1.0,
        double q = 0.0001,
        double r = 1.0)
    {
        // Sensitivity settings (hyperparameters)
        _q = q; // A small Q means the true asset ratio changes slowly
        _r = r; // R sets the level of random noise in prices

        Beta = initialBeta;
        P = initialErrorCovariance;
    }

    public void Update(double priceX, double priceY)
    {
        // Guard against "poisoning" the filter: NaN/Infinity in prices make Beta and Sigma irreversibly invalid.
        if (!double.IsFinite(priceX) || !double.IsFinite(priceY))
        {
            return;
        }

        // Error covariance of the estimate
        P += _q;

        // Measurement
        H = priceX;

        // Innovation covariance (S = H*P*H^T + R)
        S = H * P * H + _r;

        // Kalman Gain
        K = (P * H) / S;

        // Compute the prediction error (the gap between the actual Y and the predicted one)
        Spread = priceY - Beta * priceX;

        // Update beta based on the error weighted by the Kalman gain
        Beta += K * Spread;

        // Update the error covariance for the next step
        P = (1.0 - K * H) * P;

        Sigma = Math.Sqrt(S);
    }
}
