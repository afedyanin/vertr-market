namespace Market.Core.Models;

public struct HedgeResult
{
    public int LotsX;
    public int LotsY;
    public double ActualBeta;
    public double ErrorPercent;
    public bool IsLimitExceeded;

    public override string ToString()
    {
        return $"LotsX={LotsX} LotsY={LotsY} ActualBeta={ActualBeta:N6} ErrorPercent={ErrorPercent:N6} IsLimitExceeded={IsLimitExceeded}";
    }
}