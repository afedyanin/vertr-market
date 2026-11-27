namespace Market.Infrastructure.Execution;

/// <summary>
/// The order commission that must be attributed to trades exactly once.
/// </summary>
/// <remarks>
/// T-Invest reports the commission for the whole order in <c>PostOrderResponse</c>, while
/// trades arrive as separate messages. This class ensures that
/// the commission is accounted for in only one batch of trades, even if the response to
/// <c>PostOrder</c> and the trade stream are processed concurrently.
/// </remarks>
public sealed class OrderCommission
{
    private int _applied;

    public OrderCommission(decimal amount)
    {
        if (amount < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Commission cannot be negative.");
        }

        Amount = amount;
    }

    /// <summary>Commission amount in the account currency.</summary>
    public decimal Amount { get; }

    /// <summary>
    /// Returns the commission on the first call and <see langword="false"/> on
    /// subsequent calls. A zero commission is never returned.
    /// </summary>
    public bool TryTake(out decimal commission)
    {
        if (Amount <= 0m || Interlocked.Exchange(ref _applied, 1) != 0)
        {
            commission = 0m;
            return false;
        }

        commission = Amount;
        return true;
    }
}
