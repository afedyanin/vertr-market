namespace Market.BacktestEngine;

/// <summary>
/// Error in the backtest configuration or run.
/// </summary>
public sealed class BacktestConfigurationException : Exception
{
    public BacktestConfigurationException(string message)
        : base(message)
    {
    }

    public BacktestConfigurationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
