namespace Market.Backtest.Tests.Harness;

public sealed record BacktestExecutionOptions
{
    /// <summary>
    /// Проскальзывание в процентах (0.1 = 0.1%). Применяется к цене каждого
    /// уровня: покупка дорожает, продажа дешевеет.
    /// </summary>
    public double SlippagePercent { get; init; }

    /// <summary>
    /// Комиссия в процентах от объёма сделки (0.05 = 0.05%). Записывается в
    /// </summary>
    public double CommissionPercent { get; init; }

    /// <summary>
    /// Максимальный объём одного трейда в лотах. <c>0</c> — не дробить
    /// исполнение уровня. Например, <c>1</c> даёт по трейду на каждый лот.
    /// </summary>
    public int MaxTradeLots { get; init; }

    /// <summary>
    /// Доля доступного объёма уровня, которую может забрать заявка, в
    /// интервале <c>(0, 1]</c>. Значение меньше единицы эмулирует частичное
    /// исполнение из-за конкуренции за ликвидность.
    /// </summary>
    public double MaxLevelParticipation { get; init; } = 1.0;
}