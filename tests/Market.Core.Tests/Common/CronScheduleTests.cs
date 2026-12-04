using Market.Core.Common;

namespace Market.Core.Tests.Common;

[TestFixture]
public class CronScheduleTests
{
    private static readonly DateTime Friday = new(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Saturday = new(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Monday = new(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc);

    [Test]
    public void IsMatch_TimeInsideWindow_ReturnsTrue()
    {
        var schedule = CronSchedule.Parse("* 9-17 * * *");

        Assert.That(schedule.IsMatch(Friday.AddHours(12).AddMinutes(30).AddSeconds(45)), Is.True);
    }

    [Test]
    public void IsMatch_TimeOutsideWindow_ReturnsFalse()
    {
        var schedule = CronSchedule.Parse("* 9-17 * * *");

        Assert.Multiple(() =>
        {
            Assert.That(schedule.IsMatch(Friday.AddHours(8).AddMinutes(59)), Is.False);
            Assert.That(schedule.IsMatch(Friday.AddHours(18)), Is.False);
        });
    }

    [Test]
    public void IsMatch_WeekdayExpression_RejectsWeekend()
    {
        var schedule = CronSchedule.Parse("* 9-17 * * 1-5");

        Assert.Multiple(() =>
        {
            Assert.That(schedule.IsMatch(Saturday.AddHours(10)), Is.False);
            Assert.That(schedule.IsMatch(Monday.AddHours(10)), Is.True);
        });
    }

    [Test]
    public void IsMatch_ExpressionWithSeconds_MatchesWholeMinute()
    {
        var schedule = CronSchedule.Parse("0 0 10 * * *");

        Assert.Multiple(() =>
        {
            Assert.That(schedule.IsMatch(Friday.AddHours(10).AddSeconds(30)), Is.True);
            Assert.That(schedule.IsMatch(Friday.AddHours(10).AddMinutes(1)), Is.False);
        });
    }

    [Test]
    public void IsMatch_UnspecifiedTimestampKind_TreatedAsUtc()
    {
        var schedule = CronSchedule.Parse("* 9-17 * * *");
        var timestamp = new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Unspecified);

        Assert.That(schedule.IsMatch(timestamp), Is.True);
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("not a cron expression")]
    public void Parse_InvalidExpression_Throws(string expression)
    {
        Assert.Throws<ArgumentException>(() => _ = CronSchedule.Parse(expression));
    }
}
