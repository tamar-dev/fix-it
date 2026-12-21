using Microsoft.EntityFrameworkCore;
using SederBabayit.Application.Library;
using SederBabayit.Application.Planning;
using SederBabayit.Domain;

namespace SederBabayit.Application;

/// <summary>Who is calling: resolved from the sign-in cookie by the API layer.</summary>
public sealed record Caller(string UserId, Guid HouseholdId);

public sealed class HomeService(IAppDbContext db, TimeProvider clock)
{
    /// <summary>Completions older than this do not affect any plan (longest preset interval is a year).</summary>
    private const int HistoryDays = 400;

    private async Task<Household> HouseholdAsync(Caller c, CancellationToken ct) =>
        await db.Households.FirstOrDefaultAsync(h => h.Id == c.HouseholdId, ct) ?? throw new NotFoundException();

    private async Task<HouseTask> TaskAsync(Caller c, Guid id, CancellationToken ct) =>
        await db.Tasks.FirstOrDefaultAsync(t => t.Id == id && t.HouseholdId == c.HouseholdId, ct) ?? throw new NotFoundException("המשימה לא נמצאה.");

    private Task<Dictionary<Guid, bool>> OverridesAsync(Guid householdId, DateOnly date, CancellationToken ct) =>
        db.DayOverrides.Where(o => o.HouseholdId == householdId && o.Date == date).ToDictionaryAsync(o => o.TaskId, o => o.IsAdded, ct);

    private async Task<(List<HouseTask> Tasks, CompletionIndex Index)> LoadAsync(Guid householdId, DateOnly today, CancellationToken ct)
    {
        var tasks = await db.Tasks.Where(t => t.HouseholdId == householdId).ToListAsync(ct);
        var from = today.AddDays(-HistoryDays);
        var done = await db.Completions.Where(x => x.HouseholdId == householdId && x.Date >= from)
            .Select(x => new { x.TaskId, x.Date }).ToListAsync(ct);
        return (tasks, new CompletionIndex(done.Select(d => (d.TaskId, d.Date))));
    }

    private static TaskDto ToDto(HouseTask t, DateOnly today, CompletionIndex idx)
    {
        var last = idx.LastBefore(t.Id, today.AddDays(1));
        DateOnly? next = t.Kind switch
        {
            TaskKind.Accumulating => (last ?? t.Baseline) is { } from ? from.AddDays(t.Interval!.Value.ApproxDays) : today,
            TaskKind.OnDemand => null,
            _ => Enumerable.Range(idx.DoneOn(t.Id, today) ? 1 : 0, 8).Select(today.AddDays)
                    .FirstOrDefault(d => t.Days.Includes(d.DayOfWeek))
        };
        return new TaskDto(t.Id, t.Name, t.Category, t.EstMinutes, t.Kind, t.Interval.ToDto(), t.Days.ToArray(),
            t.IsMust, t.IsPaused, last, next);
    }

    // ---- me / household -------------------------------------------------

    public async Task<MeDto> MeAsync(Caller c, CancellationToken ct)
    {
        var h = await HouseholdAsync(c, ct);
        var p = await db.Profiles.FirstAsync(x => x.Id == c.UserId, ct);
        return new MeDto(new UserDto(p.Id, p.Email, p.DisplayName), h.ToDto(),
            new ReminderDto(p.ReminderEnabled, p.ReminderTime.ToString("HH:mm")));
    }

    public async Task UpdateHouseholdAsync(Caller c, HouseholdInput input, CancellationToken ct)
    {
        var h = await HouseholdAsync(c, ct);
        h.Rename(input.Name);
        h.SetWeeklyGoal(input.WeeklyGoal);
        h.SetDays(input.Days.ToDays());
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateReminderAsync(Caller c, ReminderInput input, CancellationToken ct)
    {
        if (!TimeOnly.TryParseExact(input.Time, "HH:mm", out var time)) throw new DomainException("שעה לא תקינה.");
        var p = await db.Profiles.FirstAsync(x => x.Id == c.UserId, ct);
        p.SetReminder(input.Enabled, time);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<MemberDto>> MembersAsync(Caller c, CancellationToken ct) =>
        (await db.Profiles.Where(p => p.HouseholdId == c.HouseholdId).OrderBy(p => p.DisplayName).ToListAsync(ct))
        .Select(p => new MemberDto(p.Id, p.DisplayName, p.Email, p.Id == c.UserId)).ToList();

    public async Task<InviteDto> CreateInviteAsync(Caller c, CancellationToken ct)
    {
        var inv = HouseholdInvite.Create(c.HouseholdId, c.UserId, clock.GetUtcNow());
        db.Invites.Add(inv);
        await db.SaveChangesAsync(ct);
        return new InviteDto(inv.Code, inv.ExpiresAt);
    }

    // ---- onboarding -------------------------------------------------------

    public static IReadOnlyList<LibraryItemDto> Library() => TaskLibrary.Items.Select(i => new LibraryItemDto(
        i.Key, i.Name, i.Category, i.EstMinutes, i.Kind, i.Interval.ToDto(), i.Days.ToArray(), i.IsMust, i.SelectedByDefault)).ToList();

    public async Task OnboardAsync(Caller c, OnboardingInput input, CancellationToken ct)
    {
        var h = await HouseholdAsync(c, ct);
        if (h.IsOnboarded) throw new ConflictException("ההקמה כבר הושלמה.");
        if (input.Tasks.Count is 0 or > 200) throw new DomainException("צריך לבחור בין 1 ל-200 משימות.");
        h.SetDays(input.Days.ToDays());
        var today = h.Today(clock.GetUtcNow());
        var i = 0;
        foreach (var t in input.Tasks)
        {
            if (t.Kind == TaskKind.Accumulating)
            {
                var interval = t.Interval.ToInterval() ?? throw new DomainException("למשימה מצטברת חייבת להיות תדירות.");
                db.Tasks.Add(HouseTask.CreateAccumulating(h.Id, t.Name, t.Category, t.EstMinutes, interval, t.IsMust,
                    DailyPlanner.SpreadBaseline(today, interval, ++i)));
            }
            else db.Tasks.Add(Build(h.Id, t, today));
        }
        h.MarkOnboarded();
        await db.SaveChangesAsync(ct);
    }

    // ---- tasks --------------------------------------------------------------

    public async Task<IReadOnlyList<TaskDto>> TasksAsync(Caller c, CancellationToken ct)
    {
        var h = await HouseholdAsync(c, ct);
        var today = h.Today(clock.GetUtcNow());
        var (tasks, idx) = await LoadAsync(h.Id, today, ct);
        return tasks.OrderBy(t => t.Category).ThenBy(t => t.Name).Select(t => ToDto(t, today, idx)).ToList();
    }

    public async Task<TaskDto> CreateTaskAsync(Caller c, TaskInput t, CancellationToken ct)
    {
        var h = await HouseholdAsync(c, ct);
        if (await db.Tasks.CountAsync(x => x.HouseholdId == h.Id, ct) >= 300) throw new DomainException("הגעת למספר המשימות המרבי.");
        var today = h.Today(clock.GetUtcNow());
        // An accumulating task added later counts from today: first due one interval from now.
        var task = Build(h.Id, t, today);
        db.Tasks.Add(task);
        await db.SaveChangesAsync(ct);
        return ToDto(task, today, new CompletionIndex([]));
    }

    private static HouseTask Build(Guid householdId, TaskInput t, DateOnly baseline) => t.Kind switch
    {
        TaskKind.Accumulating => HouseTask.CreateAccumulating(householdId, t.Name, t.Category, t.EstMinutes,
            t.Interval.ToInterval() ?? throw new DomainException("למשימה מצטברת חייבת להיות תדירות."), t.IsMust, baseline),
        TaskKind.Slot => HouseTask.CreateSlot(householdId, t.Name, t.Category, t.EstMinutes, t.Days.ToWeekDays(), t.IsMust),
        TaskKind.OnDemand => HouseTask.CreateOnDemand(householdId, t.Name, t.Category, t.EstMinutes, t.IsMust),
        _ => throw new DomainException("סוג משימה לא מוכר.")
    };

    public async Task<TaskDto> UpdateTaskAsync(Caller c, Guid id, TaskInput t, CancellationToken ct)
    {
        var task = await TaskAsync(c, id, ct);
        task.Update(t.Name, t.Category, t.EstMinutes, t.Kind, t.Interval.ToInterval(), t.Days.ToWeekDays(), t.IsMust);
        await db.SaveChangesAsync(ct);
        var h = await HouseholdAsync(c, ct);
        var today = h.Today(clock.GetUtcNow());
        var (_, idx) = await LoadAsync(h.Id, today, ct);
        return ToDto(task, today, idx);
    }

    public async Task SetPausedAsync(Caller c, Guid id, bool paused, CancellationToken ct)
    {
        (await TaskAsync(c, id, ct)).SetPaused(paused);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteTaskAsync(Caller c, Guid id, CancellationToken ct)
    {
        db.Tasks.Remove(await TaskAsync(c, id, ct));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Ticks a task for a day. Only today or yesterday (a late-night tick) is allowed. Idempotent.</summary>
    public async Task CompleteAsync(Caller c, Guid id, DateOnly date, CancellationToken ct)
    {
        var task = await TaskAsync(c, id, ct);
        var h = await HouseholdAsync(c, ct);
        var today = h.Today(clock.GetUtcNow());
        if (date > today || date < today.AddDays(-1)) throw new DomainException("אפשר לסמן רק משימות של היום או של אתמול.");
        if (await db.Completions.AnyAsync(x => x.TaskId == id && x.Date == date, ct)) return;
        db.Completions.Add(Completion.Create(task, date, c.UserId, clock.GetUtcNow()));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            // Two members ticked the same task at once: the unique index kept one; that is the wanted result.
            if (!await db.Completions.AsNoTracking().AnyAsync(x => x.TaskId == id && x.Date == date, ct)) throw;
        }
    }

    public async Task UncompleteAsync(Caller c, Guid id, DateOnly date, CancellationToken ct)
    {
        await TaskAsync(c, id, ct);
        await db.Completions.Where(x => x.TaskId == id && x.Date == date).ExecuteDeleteAsync(ct);
    }

    public enum DayAction { Add, Remove, Restore }

    /// <summary>
    /// Changes one day's list by hand, today through six days ahead.
    /// Add: the task enters that day whatever its schedule. Remove: it is taken
    /// off. Restore: the day goes back to the automatic plan for that task.
    /// Removing an as-needed task that was only there because it was added just
    /// drops the addition, since nothing would bring it back by itself.
    /// </summary>
    public async Task ChangeDayAsync(Caller c, Guid id, DateOnly date, DayAction action, CancellationToken ct)
    {
        var task = await TaskAsync(c, id, ct);
        var h = await HouseholdAsync(c, ct);
        var today = h.Today(clock.GetUtcNow());
        if (date < today || date > today.AddDays(6)) throw new DomainException("אפשר לשנות רק את היום ואת השבוע הקרוב.");
        var existing = await db.DayOverrides.FirstOrDefaultAsync(o => o.TaskId == id && o.Date == date, ct);
        var now = clock.GetUtcNow();

        switch (action)
        {
            case DayAction.Restore:
            case DayAction.Remove when task.Kind == TaskKind.OnDemand:
                if (existing is not null) db.DayOverrides.Remove(existing);
                break;
            default:
                var add = action == DayAction.Add;
                if (existing is null) db.DayOverrides.Add(DayOverride.Create(task, date, add, c.UserId, now));
                else existing.Set(add, c.UserId, now);
                break;
        }
        await db.SaveChangesAsync(ct);
    }

    // ---- planning -------------------------------------------------------------

    public async Task<PlanDto> TodayAsync(Caller c, Energy energy, CancellationToken ct)
    {
        var h = await HouseholdAsync(c, ct);
        var today = h.Today(clock.GetUtcNow());
        var (tasks, idx) = await LoadAsync(h.Id, today, ct);
        var overrides = await OverridesAsync(h.Id, today, ct);
        var plan = DailyPlanner.Plan(today, energy, h, tasks, idx, overrides);

        var weekStart = today.AddDays(-(int)today.DayOfWeek);
        var week = Enumerable.Range(0, 7).Select(weekStart.AddDays).Select(d =>
        {
            var minutes = d == today ? plan.TotalMinutes : DailyPlanner.Plan(d, Energy.Mid, h, tasks, idx).TotalMinutes;
            return new WeekDayLoadDto(d, (int)d.DayOfWeek, minutes, h.Day(d.DayOfWeek).IsHeavy, d == today);
        }).ToList();
        var weekDone = await db.Completions.CountAsync(x => x.HouseholdId == h.Id && x.Date >= weekStart && x.Date <= today, ct);

        return new PlanDto(today, (int)today.DayOfWeek, energy, plan.CapacityMinutes, plan.IsHeavyDay, plan.DeferredCount,
            plan.Items.Select(i => new PlanItemDto(ToDto(i.Task, today, idx), i.IsDone, i.IsQuickWin, i.IsManual)).ToList(),
            plan.Removed.Select(t => ToDto(t, today, idx)).ToList(),
            new WeeklyDto(weekDone, h.WeeklyGoal), week);
    }

    /// <summary>Tomorrow's plan at normal energy, for the evening email.</summary>
    public async Task<DailyPlan> TomorrowAsync(Household h, DateOnly today, CancellationToken ct)
    {
        var tomorrow = today.AddDays(1);
        var (tasks, idx) = await LoadAsync(h.Id, tomorrow, ct);
        return DailyPlanner.Plan(tomorrow, Energy.Mid, h, tasks, idx, await OverridesAsync(h.Id, tomorrow, ct));
    }
}
