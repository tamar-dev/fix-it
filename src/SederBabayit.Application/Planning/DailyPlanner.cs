using SederBabayit.Domain;

namespace SederBabayit.Application.Planning;

public sealed record PlanItem(HouseTask Task, bool IsDone, bool IsQuickWin, double Urgency);

public sealed record DailyPlan(
    DateOnly Date,
    Energy Energy,
    int CapacityMinutes,
    bool IsHeavyDay,
    IReadOnlyList<PlanItem> Items,
    int DeferredCount)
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
    /// 1. slot tasks scheduled for the weekday always enter;
    /// 2. accumulating tasks already done today stay (so ticking one off does not move the list);
    /// 3. due accumulating tasks enter by urgency: musts always, others while the
    ///    energy-scaled capacity lasts, and on a heavy day only with high energy;
    /// 4. one short pending task is moved to the top as a quick win.
    /// </summary>
    public static DailyPlan Plan(DateOnly date, Energy energy, Household household,
        IEnumerable<HouseTask> tasks, CompletionIndex completions)
    {
        var day = household.Day(date.DayOfWeek);
        var capacity = (int)Math.Round(day.CapacityMinutes * energy.Factor());
        var active = tasks.Where(t => !t.IsPaused).ToList();

        var slots = active.Where(t => t.IsScheduledOn(date.DayOfWeek)).ToList();
        var accDone = active.Where(t => t.Kind == TaskKind.Accumulating && completions.DoneOn(t.Id, date)).ToList();
        var candidates = active
            .Where(t => t.Kind == TaskKind.Accumulating && !completions.DoneOn(t.Id, date))
            .Select(t => (Task: t, Urgency: Urgency(t, date, completions)))
            .Where(x => x.Urgency >= 1)
            .OrderByDescending(x => x.Task.IsMust)
            .ThenByDescending(x => x.Urgency)
            .ThenBy(x => x.Task.EstMinutes)
            .ThenBy(x => x.Task.Id)
            .ToList();

        var used = slots.Sum(t => t.EstMinutes) + accDone.Sum(t => t.EstMinutes);
        var picked = new List<(HouseTask Task, double Urgency)>();
        foreach (var c in candidates)
        {
            if (c.Task.IsMust) { picked.Add(c); used += c.Task.EstMinutes; continue; }
            if (day.IsHeavy && energy != Energy.High) continue;
            if (used + c.Task.EstMinutes > capacity) continue;
            picked.Add(c);
            used += c.Task.EstMinutes;
        }

        var items = slots.Select(t => (t, 0d))
            .Concat(accDone.Select(t => (t, Urgency(t, date, completions))))
            .Concat(picked)
            .Select(x => new PlanItem(x.Item1, completions.DoneOn(x.Item1.Id, date), false, x.Item2))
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

        return new DailyPlan(date, energy, capacity, day.IsHeavy, items, candidates.Count - picked.Count);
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
