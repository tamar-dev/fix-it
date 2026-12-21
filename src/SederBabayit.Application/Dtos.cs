using SederBabayit.Domain;

namespace SederBabayit.Application;

public sealed record IntervalDto(int Value, IntervalUnit Unit);

public sealed record TaskInput(
    string Name, Category Category, int EstMinutes, TaskKind Kind,
    IntervalDto? Interval, int[]? Days, bool IsMust);

public sealed record TaskDto(
    Guid Id, string Name, Category Category, int EstMinutes, TaskKind Kind,
    IntervalDto? Interval, int[] Days, bool IsMust, bool IsPaused,
    DateOnly? LastDone, DateOnly? NextDue);

public sealed record PlanItemDto(TaskDto Task, bool IsDone, bool IsQuickWin, bool IsManual);
public sealed record WeeklyDto(int Done, int Goal);
public sealed record WeekDayLoadDto(DateOnly Date, int DayOfWeek, int Minutes, bool IsHeavy, bool IsToday);

public sealed record PlanDto(
    DateOnly Date, int DayOfWeek, Energy Energy, int CapacityMinutes, bool IsHeavyDay, int DeferredCount,
    IReadOnlyList<PlanItemDto> Items, IReadOnlyList<TaskDto> Removed, WeeklyDto Weekly, IReadOnlyList<WeekDayLoadDto> Week);

public sealed record DayProfileDto(int CapacityMinutes, bool IsHeavy);
public sealed record UserDto(string Id, string Email, string DisplayName);
public sealed record HouseholdDto(Guid Id, string Name, bool IsOnboarded, int WeeklyGoal, string TimeZoneId, IReadOnlyList<DayProfileDto> Days);
public sealed record ReminderDto(bool Enabled, string Time);
public sealed record MeDto(UserDto User, HouseholdDto Household, ReminderDto Reminder);

public sealed record LibraryItemDto(
    string Key, string Name, Category Category, int EstMinutes, TaskKind Kind,
    IntervalDto? Interval, int[] Days, bool IsMust, bool SelectedByDefault);

public sealed record OnboardingInput(IReadOnlyList<TaskInput> Tasks, IReadOnlyList<DayProfileDto> Days);
public sealed record HouseholdInput(string Name, int WeeklyGoal, IReadOnlyList<DayProfileDto> Days);
public sealed record ReminderInput(bool Enabled, string Time);
public sealed record MemberDto(string Id, string DisplayName, string Email, bool IsMe);
public sealed record InviteDto(string Code, DateTimeOffset ExpiresAt);

public static class Mapping
{
    public static int[] ToArray(this WeekDays d) =>
        Enumerable.Range(0, 7).Where(i => d.Includes((DayOfWeek)i)).ToArray();

    public static WeekDays ToWeekDays(this int[]? days)
    {
        var w = WeekDays.None;
        foreach (var d in days ?? [])
        {
            if (d is < 0 or > 6) throw new DomainException("יום לא תקין.");
            w |= (WeekDays)(1 << d);
        }
        return w;
    }

    public static IntervalDto? ToDto(this Interval? i) => i is { } v ? new IntervalDto(v.Value, v.Unit) : null;

    public static Interval? ToInterval(this IntervalDto? i) => i is null ? null : Interval.Create(i.Value, i.Unit);

    public static HouseholdDto ToDto(this Household h) => new(h.Id, h.Name, h.IsOnboarded, h.WeeklyGoal, h.TimeZoneId,
        h.Days.Select(d => new DayProfileDto(d.CapacityMinutes, d.IsHeavy)).ToList());

    public static List<DayProfile> ToDays(this IReadOnlyList<DayProfileDto> days) =>
        days.Select(d => new DayProfile(d.CapacityMinutes, d.IsHeavy)).ToList();
}
