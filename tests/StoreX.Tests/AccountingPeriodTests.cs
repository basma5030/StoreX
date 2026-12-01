using StoreX.Api.Modules.Accounting.Domain;

namespace StoreX.Tests;

public class AccountingPeriodTests
{
    private static readonly DateOnly Start = new(2026, 1, 1);
    private static readonly DateOnly End = new(2026, 1, 31);

    [Fact]
    public void Constructor_ShouldCreateOpenPeriod()
    {
        var period = new AccountingPeriod("  January 2026  ", Start, End);

        Assert.Equal("January 2026", period.Name);
        Assert.Equal(Start, period.StartDate);
        Assert.Equal(End, period.EndDate);
        Assert.Equal(PeriodStatus.Open, period.Status);
        Assert.True(period.IsOpen);
        Assert.Null(period.ClosedAtUtc);
        Assert.Null(period.ClosedBy);
    }

    [Fact]
    public void Constructor_WithSingleDayPeriod_ShouldSucceed()
    {
        var period = new AccountingPeriod("One day", Start, Start);

        Assert.True(period.Contains(Start));
    }

    [Fact]
    public void Constructor_WithEndBeforeStart_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(
            () => new AccountingPeriod("Bad", End, Start));
    }

    [Fact]
    public void Constructor_WithBlankName_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(
            () => new AccountingPeriod("   ", Start, End));
    }

    [Fact]
    public void Constructor_WithTooLongName_ShouldThrow()
    {
        var name = new string('A', AccountingPeriod.NameMaxLength + 1);

        Assert.Throws<ArgumentException>(
            () => new AccountingPeriod(name, Start, End));
    }

    [Fact]
    public void Contains_ShouldIncludeBoundariesAndExcludeOutsideDates()
    {
        var period = new AccountingPeriod("January 2026", Start, End);

        Assert.True(period.Contains(Start));
        Assert.True(period.Contains(End));
        Assert.True(period.Contains(new DateOnly(2026, 1, 15)));
        Assert.False(period.Contains(Start.AddDays(-1)));
        Assert.False(period.Contains(End.AddDays(1)));
    }

    [Fact]
    public void Close_ShouldSetClosedState()
    {
        var period = new AccountingPeriod("January 2026", Start, End);
        var closedAt = new DateTime(2026, 2, 1, 8, 0, 0, DateTimeKind.Utc);

        period.Close(closedAt, "  user-1  ");

        Assert.Equal(PeriodStatus.Closed, period.Status);
        Assert.False(period.IsOpen);
        Assert.Equal(closedAt, period.ClosedAtUtc);
        Assert.Equal("user-1", period.ClosedBy);
    }

    [Fact]
    public void Close_WhenAlreadyClosed_ShouldThrow()
    {
        var period = new AccountingPeriod("January 2026", Start, End);
        period.Close(DateTime.UtcNow, null);

        Assert.Throws<InvalidOperationException>(
            () => period.Close(DateTime.UtcNow, null));
    }

    [Fact]
    public void UpdateDetails_WhenOpen_ShouldChangeNameAndDates()
    {
        var period = new AccountingPeriod("January 2026", Start, End);

        period.UpdateDetails(
            "Q1 2026", Start, new DateOnly(2026, 3, 31));

        Assert.Equal("Q1 2026", period.Name);
        Assert.Equal(new DateOnly(2026, 3, 31), period.EndDate);
    }

    [Fact]
    public void UpdateDetails_WhenClosed_ShouldThrow()
    {
        var period = new AccountingPeriod("January 2026", Start, End);
        period.Close(DateTime.UtcNow, null);

        Assert.Throws<InvalidOperationException>(
            () => period.UpdateDetails("New", Start, End));
    }

    [Fact]
    public void Reopen_ShouldClearClosedState()
    {
        var period = new AccountingPeriod("January 2026", Start, End);
        period.Close(DateTime.UtcNow, "user-1");

        period.Reopen();

        Assert.True(period.IsOpen);
        Assert.Null(period.ClosedAtUtc);
        Assert.Null(period.ClosedBy);
    }

    [Fact]
    public void Reopen_WhenAlreadyOpen_ShouldThrow()
    {
        var period = new AccountingPeriod("January 2026", Start, End);

        Assert.Throws<InvalidOperationException>(() => period.Reopen());
    }
}
