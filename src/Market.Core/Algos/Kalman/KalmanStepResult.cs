namespace Market.Core.Algos.Kalman;

public readonly struct KalmanStepResult
{
    public double Beta { get; }
    public double Alpha { get; }
    public double Spread { get; }
    public double ZScore { get; }
    public double X { get; }
    public double Y { get; }

    public bool IsFinite => double.IsFinite(Beta)
        && double.IsFinite(Alpha)
        && double.IsFinite(Spread)
        && double.IsFinite(ZScore);

    public KalmanStepResult(double beta, double alpha, double spread, double zScore, double x, double y)
    {
        Beta = beta;
        Alpha = alpha;
        Spread = spread;
        ZScore = zScore;
        X = x;
        Y = y;
    }
}

