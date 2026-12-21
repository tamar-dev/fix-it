namespace SederBabayit.Domain;

public enum Energy { Low = 0, Mid = 1, High = 2 }

public static class EnergyExtensions
{
    /// <summary>Multiplier on the day's normal capacity.</summary>
    public static double Factor(this Energy e) => e switch
    {
        Energy.Low => 0.45,
        Energy.Mid => 1.0,
        Energy.High => 1.6,
        _ => 1.0
    };
}

public readonly record struct DayProfile(int CapacityMinutes, bool IsHeavy);

public sealed class Household
{
    public const int MaxCapacity = 600;

    public Guid Id { get; private set; }
    public string Name { get; private set; } = "";
    /// <summary>IANA zone used to decide what "today" is for this household.</summary>
    public string TimeZoneId { get; private set; } = "Asia/Jerusalem";
    public int WeeklyGoal { get; private set; } = 25;
    public bool IsOnboarded { get; private set; }
    /// <summary>Indexed by <see cref="DayOfWeek"/> (Sunday = 0). Stored as 7 rows.</summary>
    public List<DayProfile> Days { get; private set; } = DefaultDays();
    public DateTimeOffset CreatedAt { get; private set; }

    private Household() { }

    public static Household Create(string name, string timeZoneId = "Asia/Jerusalem")
    {
        var h = new Household { Id = Guid.NewGuid(), CreatedAt = DateTimeOffset.UtcNow };
        h.Rename(name);
        h.SetTimeZone(timeZoneId);
        return h;
    }

    public static List<DayProfile> DefaultDays() =>
    [
        new(100, false), new(100, false), new(100, false), new(100, false),
        new(120, true), new(150, true), new(20, false)
    ];

    public DayProfile Day(DayOfWeek d) => Days[(int)d];

    public void Rename(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length is 0 or > 60) throw new DomainException("שם משק הבית חייב להכיל 1 עד 60 תווים.");
        Name = name;
    }

    public void SetTimeZone(string tz)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(tz, out _)) throw new DomainException("אזור זמן לא מוכר.");
        TimeZoneId = tz;
    }

    public void SetDays(IReadOnlyList<DayProfile> days)
    {
        if (days.Count != 7) throw new DomainException("צריך הגדרה לכל 7 ימי השבוע.");
        if (days.Any(d => d.CapacityMinutes is < 0 or > MaxCapacity))
            throw new DomainException($"הזמן היומי חייב להיות בין 0 ל-{MaxCapacity} דקות.");
        Days = [.. days];
    }

    public void SetWeeklyGoal(int goal)
    {
        if (goal is < 1 or > 500) throw new DomainException("היעד השבועי חייב להיות בין 1 ל-500.");
        WeeklyGoal = goal;
    }

    public void MarkOnboarded() => IsOnboarded = true;

    public DateOnly Today(DateTimeOffset utcNow) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId)).DateTime);
}
