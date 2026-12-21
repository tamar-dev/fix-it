using SederBabayit.Domain;

namespace SederBabayit.Application.Planning;

public sealed record PlanItem(HouseTask Task, bool IsDone, bool IsQuickWin, double Urgency, bool IsManual = false);

public sealed record DailyPlan(
    DateOnly Date,
    Energy Energy,
    int CapacityMinutes,
    bool IsHeavyDay,
    IReadOnlyList<PlanItem> Items,
    int DeferredCount,
    IReadOnlyList<HouseTask> Removed)
{
    public int TotalMinutes => Items.Sum(i => i.Task.EstMinutes);
    public int RemainingMinutes => Items.Where(i => !i.IsDone).Sum(i => i.Task.EstMinutes);
    public int DoneCount => Items.Count(i => i.IsDone);
}

/// <summary>
/// Read-only view of completions the planner needs: which tasks were done on a
/// day, and each task's last completion before a day.
/// </summary>
public sealed class CompletionIndex
{
    private readonly Dictionary<Guid, SortedSet<DateOnly>> _byTask = new();

    public CompletionIndex(IEnumerable<(Guid TaskId, DateOnly Date)> completions)
    {
        foreach (var (taskId, date) in completions)
        {
            if (!_byTask.TryGetValue(taskId, out var set)) _byTask[taskId] = set = [];
            set.Add(date);
        }
    }

    public bool DoneOn(Guid taskId, DateOnly date) => _byTask.TryGetValue(taskId, out var s) && s.Contains(date);

    public DateOnly? LastBefore(Guid taskId, DateOnly date)
    {
        if (!_byTask.TryGetValue(taskId, out var s)) return null;
        var view = s.GetViewBetween(DateOnly.MinValue, date.AddDays(-1));
        return view.Count == 0 ? null : view.Max;
    }
}

public static class DailyPlanner
{
    public const int QuickWinMaxMinutes = 5;
    /// <summary>Urgency for a task that was never done and has no baseline: always first.</summary>
    public const double NeverDoneUrgency = 9;

    /// <summary>
    /// Days since the last completion (or baseline) divided by the interval.
    /// 1 means due today; above 1 means waiting. Only for accumulating tasks.
    /// </summary>
    public static double Urgency(HouseTask task, DateOnly date, CompletionIndex completions)
    {
        if (task.Kind != TaskKind.Accumulating || task.Interval is not { } interval) return 0;
        var last = completions.LastBefore(task.Id, date);
        if (task.Baseline is { } b && b < date && (last is null || b > last)) last = b;
        if (last is null) return NeverDoneUrgency;
        return (date.DayNumber - last.Value.DayNumber) / (double)interval.ApproxDays;
    }

    /// <summary>
    /// Builds the plan for one day:
    /// 1. tasks someone added to the day by hand always enter (any kind, even when not due);
    /// 2. slot tasks scheduled for the weekday enter, unless taken off the day;
    /// 3. tasks already done that day stay (so ticking one off does not move the list);
    /// 4. due accumulating tasks enter by urgency: musts always, others while the
    ///    energy-scaled capacity lasts, and on a heavy day only with high energy;
    /// 5. one short pending task is moved to the top as a quick win.
    /// A task taken off the day is left out (unless already done) and does not count as deferred.
    /// As-needed tasks never enter by themselves.
    /// </summary>
    /// <param name="overrides">Task id → true if added to this day, false if removed from it.</param>
    public static DailyPlan Plan(DateOnly date, Energy energy, Household household,
        IEnumerable<HouseTask> tasks, CompletionIndex completions, IReadOnlyDictionary<Guid, bool>? overrides = null)
    {
        overrides ??= new Dictionary<Guid, bool>();
        var day = household.Day(date.DayOfWeek);
        var capacity = (int)Math.Round(day.CapacityMinutes * energy.Factor());
        var all = tasks.ToList();
        bool Done(HouseTask t) => completions.DoneOn(t.Id, date);
        bool Added(HouseTask t) => overrides.TryGetValue(t.Id, out var a) && a;
        bool Removed(HouseTask t) => overrides.TryGetValue(t.Id, out var a) && !a && !Done(t);

        var included = new List<(HouseTask Task, double Urgency, bool Manual)>();
        var seen = new HashSet<Guid>();
        void Include(HouseTask t, bool manual)
        {
            if (seen.Add(t.Id)) included.Add((t, Urgency(t, date, completions), manual));
        }

        foreach (var t in all.Where(Added)) Include(t, manual: true);
        var active = all.Where(t => !t.IsPaused && !Removed(t)).ToList();
        foreach (var t in active.Where(t => t.IsScheduledOn(date.DayOfWeek))) Include(t, false);
        foreach (var t in active.Where(Done)) Include(t, false);

        var candidates = active
            .Where(t => t.Kind == TaskKind.Accumulating && !seen.Contains(t.Id))
            .Select(t => (Task: t, Urgency: Urgency(t, date, completions)))
            .Where(x => x.Urgency >= 1)
            .OrderByDescending(x => x.Task.IsMust)
            .ThenByDescending(x => x.Urgency)
            .ThenBy(x => x.Task.EstMinutes)
            .ThenBy(x => x.Task.Id)
            .ToList();

        var used = included.Sum(x => x.Task.EstMinutes);
        var deferred = 0;
        foreach (var c in candidates)
        {
            var fits = c.Task.IsMust || ((!day.IsHeavy || energy == Energy.High) && used + c.Task.EstMinutes <= capacity);
            if (!fits) { deferred++; continue; }
            Include(c.Task, false);
            used += c.Task.EstMinutes;
        }

        var items = included
            .Select(x => new PlanItem(x.Task, Done(x.Task), false, x.Urgency, x.Manual))
            .OrderByDescending(i => i.IsDone)
            .ThenByDescending(i => i.Task.IsMust)
            .ToList();

        var quick = items.Where(i => !i.IsDone && i.Task.EstMinutes <= QuickWinMaxMinutes)
            .OrderBy(i => i.Task.EstMinutes).FirstOrDefault();
        if (quick is not null)
        {
            items.Remove(quick);
            var firstPending = items.FindIndex(i => !i.IsDone);
            items.Insert(firstPending < 0 ? items.Count : firstPending, quick with { IsQuickWin = true });
        }

        // Only list removals that hid something: a task that would otherwise be on today's list.
        var removed = all.Where(t => Removed(t) && !t.IsPaused &&
            (t.IsScheduledOn(date.DayOfWeek) || (t.Kind == TaskKind.Accumulating && Urgency(t, date, completions) >= 1))).ToList();
        return new DailyPlan(date, energy, capacity, day.IsHeavy, items, deferred, removed);
    }

    /// <summary>Returns the pending items that fit in the given minutes, in plan order ("I only have 10 minutes").</summary>
    public static IReadOnlyList<PlanItem> FitIn(DailyPlan plan, int minutes)
    {
        var result = new List<PlanItem>();
        var sum = 0;
        foreach (var i in plan.Items.Where(i => !i.IsDone))
        {
            if (sum + i.Task.EstMinutes > minutes) continue;
            result.Add(i);
            sum += i.Task.EstMinutes;
        }
        return result;
    }

    /// <summary>
    /// Baselines for new accumulating tasks, spread over each task's cycle so that
    /// roughly 1/interval of them fall due on the first day (golden-ratio spacing,
    /// deterministic). Offset is 1..interval days back.
    /// </summary>
    public static DateOnly SpreadBaseline(DateOnly today, Interval interval, int index)
    {
        const double phi = 0.6180339887498949;
        var frac = (index * phi) % 1;
        var back = (int)Math.Floor(interval.ApproxDays * frac) + 1;
        return today.AddDays(-back);
    }
}
