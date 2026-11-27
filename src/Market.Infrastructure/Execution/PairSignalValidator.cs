namespace Market.Infrastructure.Execution;

/// <summary>
/// Validation of a pair of quantities before sending orders.
/// </summary>
public static class PairSignalValidator
{
    /// <summary>
    /// A pair is valid when both legs are non-zero and have opposite signs.
    /// A zero or same-direction pair is not a pair order but a directional
    /// position, so such a signal must be rejected.
    /// </summary>
    public static bool TryValidate(int xQtyLots, int yQtyLots, out string error)
    {
        if (xQtyLots == 0 || yQtyLots == 0)
        {
            error = "Pair quantities must be non-zero.";
            return false;
        }

        if (Math.Sign(xQtyLots) == Math.Sign(yQtyLots))
        {
            error = "Pair quantities must have opposite signs.";
            return false;
        }

        // Math.Abs(int.MinValue) throws OverflowException.
        if (xQtyLots == int.MinValue || yQtyLots == int.MinValue)
        {
            error = "Pair quantities are out of supported range.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}
