namespace Market.Core.Algos.Kalman;

public class RandomKalmanFilter
{
    public KalmanStepResult Update(double y, double x)
    {
        // TODO: Implement this: Generate random values
        var beta = 1.0;
        var alhpa = 1.0;
        var spread = 1.0;
        var zScore = 1.0;

        return new KalmanStepResult(beta, alhpa, spread, zScore);
    }
}
