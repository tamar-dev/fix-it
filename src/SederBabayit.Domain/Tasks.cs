namespace SederBabayit.Domain;

/// <summary>What happens when a task is not done on time.</summary>
public enum TaskKind
{
    /// <summary>Stays pending until done; next due date counts from the last completion.</summary>
    Accumulating = 0,
    /// <summary>Bound to fixed weekdays; a missed day is skipped, never carried over.</summary>
    Slot = 1,
    /// <summary>No schedule: enters a day's list only when someone adds it ("as needed").</summary>
    OnDemand = 2
}

public enum Category { Kitchen = 0, Laundry = 1, Cleaning = 2, Kids = 3, Entry = 4, Other = 5 }

public enum IntervalUnit { Day = 0, Week = 1, Month = 2, Year = 3 }

public readonly record struct Interval(int Value, IntervalUnit Unit)
{
    public int ApproxDays => Value * Unit switch
    {
        IntervalUnit.Day => 1,
        IntervalUnit.Week => 7,
        IntervalUnit.Month => 30,
        IntervalUnit.Year => 365,
        _ => throw new ArgumentOutOfRangeException(nameof(Unit))
    };

    public static Interval Create(int value, IntervalUnit unit)
    {
        if (value is < 1 or > 365) throw new DomainException("התדירות חייבת להיות בין 1 ל-365.");
        if (!Enum.IsDefined(unit)) throw new DomainException("יחידת תדירות לא מוכרת.");
        return new Interval(value, unit);
    }
}

/// <summary>Bit per weekday, Sunday = bit 0, matching <see cref="DayOfWeek"/>.</summary>
[Flags]
public enum WeekDays
{
    None = 0,
    Sunday = 1, Monday = 2, Tuesday = 4, Wednesday = 8, Thursday = 16, Friday = 32, Saturday = 64,
    All = 127
}

public static class WeekDaysExtensions
{
    public static bool Includes(this WeekDays days, DayOfWeek day) => (days & (WeekDays)(1 << (int)day)) != 0;
}

public sealed class HouseTask
{
    public Guid Id { get; private set; }
    public Guid HouseholdId { get; private set; }
    public string Name { get; private set; } = "";
    public Category Category { get; private set; }
    public int EstMinutes { get; private set; }
    public TaskKind Kind { get; private set; }
    // Stored as two columns; exposed as one value.
    private int? _intervalValue;
    private IntervalUnit? _intervalUnit;
    /// <summary>Set for <see cref="TaskKind.Accumulating"/> only.</summary>
    public Interval? Interval => _intervalValue is { } v && _intervalUnit is { } u ? new Interval(v, u) : null;
    /// <summary>Set for <see cref="TaskKind.Slot"/> only.</summary>
    public WeekDays Days { get; private set; }
    /// <summary>Stays in the plan on low-energy and heavy days.</summary>
    public bool IsMust { get; private set; }
    public bool IsPaused { get; private set; }
    /// <summary>
    /// Stands in for a last completion before the task was ever done, so new
    /// tasks are spread over their cycle instead of all falling due on day one.
    /// </summary>
    public DateOnly? Baseline { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private HouseTask() { }

    public static HouseTask CreateAccumulating(Guid householdId, string name, Category category, int estMinutes,
        Interval interval, bool isMust = false, DateOnly? baseline = null)
    {
        var t = new HouseTask { Id = Guid.NewGuid(), HouseholdId = householdId, CreatedAt = DateTimeOffset.UtcNow };
        t.Update(name, category, estMinutes, TaskKind.Accumulating, interval, WeekDays.None, isMust);
        t.Baseline = baseline;
        return t;
    }

    public static HouseTask CreateSlot(Guid householdId, string name, Category category, int estMinutes,
        WeekDays days, bool isMust = false)
    {
        var t = new HouseTask { Id = Guid.NewGuid(), HouseholdId = householdId, CreatedAt = DateTimeOffset.UtcNow };
        t.Update(name, category, estMinutes, TaskKind.Slot, null, days, isMust);
        return t;
    }

    public void Update(string name, Category category, int estMinutes, TaskKind kind, Interval? interval,
        WeekDays days, bool isMust)
    {
        name = (name ?? "").Trim();
        if (name.Length is 0 or > 80) throw new DomainException("שם המשימה חייב להכיל 1 עד 80 תווים.");
        if (estMinutes is < 1 or > 600) throw new DomainException("הזמן המשוער חייב להיות בין 1 ל-600 דקות.");
        if (!Enum.IsDefined(category)) throw new DomainException("קטגוריה לא מוכרת.");
        switch (kind)
        {
            case TaskKind.Accumulating when interval is null:
                throw new DomainException("למשימה מצטברת חייבת להיות תדירות.");
            case TaskKind.Slot when (days & WeekDays.All) == WeekDays.None:
                throw new DomainException("למשימה לפי מועד חייב להיות לפחות יום אחד.");
            case TaskKind.Accumulating:
            case TaskKind.Slot:
            case TaskKind.OnDemand:
                break;
            default:
                throw new DomainException("סוג משימה לא מוכר.");
        }

        Name = name;
        Category = category;
        EstMinutes = estMinutes;
        Kind = kind;
        _intervalValue = kind == TaskKind.Accumulating ? interval!.Value.Value : null;
        _intervalUnit = kind == TaskKind.Accumulating ? interval!.Value.Unit : null;
        Days = kind == TaskKind.Slot ? days & WeekDays.All : WeekDays.None;
        IsMust = isMust;
    }

    public static HouseTask CreateOnDemand(Guid householdId, string name, Category category, int estMinutes, bool isMust = false)
    {
        var t = new HouseTask { Id = Guid.NewGuid(), HouseholdId = householdId, CreatedAt = DateTimeOffset.UtcNow };
        t.Update(name, category, estMinutes, TaskKind.OnDemand, null, WeekDays.None, isMust);
        return t;
    }

    public void SetPaused(bool paused) => IsPaused = paused;

    public bool IsScheduledOn(DayOfWeek day) => Kind == TaskKind.Slot && Days.Includes(day);
}

public sealed class Completion
{
    public Guid Id { get; private set; }
    public Guid HouseholdId { get; private set; }
    public Guid TaskId { get; private set; }
    /// <summary>The household-local day the task counts for.</summary>
    public DateOnly Date { get; private set; }
    public string CompletedByUserId { get; private set; } = "";
    public DateTimeOffset CompletedAt { get; private set; }
    public int? ActualMinutes { get; private set; }

    private Completion() { }

    public static Completion Create(HouseTask task, DateOnly date, string userId, DateTimeOffset at, int? actualMinutes = null)
    {
        if (actualMinutes is < 1 or > 600) throw new DomainException("זמן בפועל לא תקין.");
        return new Completion
        {
            Id = Guid.NewGuid(), HouseholdId = task.HouseholdId, TaskId = task.Id, Date = date,
            CompletedByUserId = userId, CompletedAt = at, ActualMinutes = actualMinutes
        };
    }
}

/// <summary>
/// A person's change to one day's list: a task added by hand (even when not
/// due, or an as-needed task), or a task taken off that day. One per task per day.
/// </summary>
public sealed class DayOverride
{
    public Guid Id { get; private set; }
    public Guid HouseholdId { get; private set; }
    public Guid TaskId { get; private set; }
    public DateOnly Date { get; private set; }
    /// <summary>True: added to the day. False: removed from it.</summary>
    public bool IsAdded { get; private set; }
    public string ByUserId { get; private set; } = "";
    public DateTimeOffset At { get; private set; }

    private DayOverride() { }

    public static DayOverride Create(HouseTask task, DateOnly date, bool isAdded, string userId, DateTimeOffset at) => new()
    {
        Id = Guid.NewGuid(), HouseholdId = task.HouseholdId, TaskId = task.Id, Date = date,
        IsAdded = isAdded, ByUserId = userId, At = at
    };

    public void Set(bool isAdded, string userId, DateTimeOffset at) { IsAdded = isAdded; ByUserId = userId; At = at; }
}

public sealed class DomainException(string message) : Exception(message);
