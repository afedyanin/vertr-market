namespace Market.Core.Algos.Common;

// Estimates cointegration and the mean-reversion speed (OU process) via the spread AR(1): Spread_t = Phi * Spread_{t-1}
public class CointegrationEstimator
{
    // Online AR(1) estimate for the spread (Ornstein-Uhlenbeck model)
    private double _prevSpread = 0.0;
    private double _phi = 0.9; // Autoregressive coefficient (must be < 1.0 for cointegration)
    private double _p = 0.1;
    private readonly double _q = 0.001;  // Sensitivity to changes in the mean-reversion speed
    private readonly double _r = 0.05;

    public double HalfLife { get; private set; } = double.PositiveInfinity;
    public bool IsCointegrated { get; private set; } = false;

    public void Update(double spread)
    {
        HalfLife = double.PositiveInfinity;
        IsCointegrated = false;

        if (_prevSpread != 0.0)
        {
            _p += _q;
            var s = _prevSpread * _p * _prevSpread + _r;
            var k = (_p * _prevSpread) / s;

            // Adjust Phi based on how closely the spread followed the previous value
            _phi += k * (spread - (_phi * _prevSpread));
            _p = (1.0 - k * _prevSpread) * _p;

            // Clamp Phi to physical bounds to avoid blowing up the algorithm
            _phi = Math.Clamp(_phi, -0.999, 1.5);

            // Convert the AR(1) parameter into the continuous mean-reversion speed of the OU process (Kappa)
            // If Phi >= 1, the series is non-stationary (cointegration is broken)
            if (_phi > 0 && _phi < 1.0)
            {
                var kappa = -Math.Log(_phi); // Discrete step = 1 second, delta_t is not needed
                HalfLife = Math.Log(2.0) / kappa;
                IsCointegrated = true;
            }
        }

        _prevSpread = spread;
    }
}
