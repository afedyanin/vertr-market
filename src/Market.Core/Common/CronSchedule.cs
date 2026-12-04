using Cronos;

namespace Market.Core.Common;

/// <summary>
/// Matches timestamps against a cron expression in UTC.
/// A timestamp matches when the expression has an occurrence within the same
/// minute, so the seconds part of the timestamp is ignored.
/// </summary>
public sealed class CronSchedule
{
    private readonly CronExpression _expression;

    private CronSchedule(CronExpression expression)
    {
        _expression = expression;
    }

    public static CronSchedule Parse(string expression)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);

        var trimmed = expression.Trim();

        if (CronExpression.TryParse(trimmed, CronFormat.Standard, out var standard))
        {
            return new CronSchedule(standard);
        }

        if (CronExpression.TryParse(trimmed, CronFormat.IncludeSeconds, out var withSeconds))
        {
            return new CronSchedule(withSeconds);
        }

        throw new ArgumentException(
            $"Invalid cron expression: '{expression}'.",
            nameof(expression));
    }

    public bool IsMatch(DateTime timestamp)
    {
        var utc = ToUtc(timestamp);
        var minuteStart = new DateTime(
            utc.Year,
            utc.Month,
            utc.Day,
            utc.Hour,
            utc.Minute,
            0,
            DateTimeKind.Utc);

        var occurrence = _expression.GetNextOccurrence(minuteStart, inclusive: true);

        return occurrence.HasValue && occurrence.Value < minuteStart.AddMinutes(1);
    }

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
