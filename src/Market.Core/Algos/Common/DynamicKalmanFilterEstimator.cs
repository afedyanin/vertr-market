namespace Market.Core.Algos.Common;

/*
EVENT-DRIVEN DYNAMIC KALMAN (LAV): accepts asynchronous ticks from either instrument,
stores the latest order book state of the partner leg, computes the real dt between events to scale QBeta,
and applies a data staleness penalty to RBeta.
*/

public class DynamicKalmanFilterEstimator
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

    private double? _priceX;
    private double? _priceY;

    private DateTime _lastEventTime = DateTime.MinValue;
    private DateTime _lastUpdateXTime = DateTime.MinValue;
    private DateTime _lastUpdateYTime = DateTime.MinValue;


    public DynamicKalmanFilterEstimator(
        double initialBeta = 1.0,
        double initialErrorCovariance = 1.0,
        double q = 0.00005,
        double r = 0.01)
    {
        // Sensitivity settings (hyperparameters)
        _q = q; // A small Q means the true asset ratio changes slowly
        _r = r; // R sets the level of random noise in prices

        Beta = initialBeta;
        P = initialErrorCovariance;
    }

    public bool HasValidData => _priceX.HasValue && _priceY.HasValue;

    public void UpdateX(double priceX, DateTime time)
    {
        // Skip invalid prices: otherwise NaN/Infinity permanently "poisons" Beta and Sigma.
        if (!double.IsFinite(priceX))
        {
            return;
        }

        _priceX = priceX;
        _lastUpdateXTime = time;
        ProcessTick(time);
    }

    public void UpdateY(double priceY, DateTime time)
    {
        if (!double.IsFinite(priceY))
        {
            return;
        }

        _priceY = priceY;
        _lastUpdateYTime = time;
        ProcessTick(time);
    }

    private void ProcessTick(DateTime timestamp)
    {
        if (!HasValidData)
        {
            _lastEventTime = timestamp;
            return;
        }

        // Compute the dynamic time step (dt)
        var dt = _lastEventTime == DateTime.MinValue ? 0 : (timestamp - _lastEventTime).TotalSeconds;
        _lastEventTime = timestamp;

        // Guard against simultaneous or network-batched events within the same microsecond
        if (dt < 0.000_001)
        {
            dt = 0.000_001;
        }

        // --- KALMAN PREDICTION STEP (Predict) accounting for dt ---
        // Process noise Q scales with time
        P += _q * dt;

        // Measurement
        H = _priceX!.Value;

        // --- DYNAMIC STALE DATA PENALTY (R adjustment) ---
        // Compute how long ago each order book was updated relative to the current event
        var timeSinceLastX = (timestamp - _lastUpdateXTime).TotalSeconds;
        var timeSinceLastY = (timestamp - _lastUpdateYTime).TotalSeconds;
        var maxStaleTime = Math.Max(timeSinceLastX, timeSinceLastY);

        // The staler one of the order books is, the more we inflate R for the current step
        var rDynamic = _r + (maxStaleTime * 0.05);

        // Innovation covariance (S = H*P*H^T + R)
        S = H * P * H + rDynamic;

        // Kalman Gain
        K = (P * H) / S;

        // Compute the prediction error (the gap between the actual Y and the predicted one)
        Spread = _priceY!.Value - Beta * _priceX.Value;

        // Update beta based on the error weighted by the Kalman gain
        Beta += K * Spread;

        // Update the error covariance for the next step
        P = (1.0 - K * H) * P;

        Sigma = Math.Sqrt(S);
    }
}
