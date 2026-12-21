using SederBabayit.Application.Planning;
using SederBabayit.Domain;

namespace SederBabayit.Tests;

public class DailyPlannerTests
{
    // 2026-12-20 is a Sunday; 2026-12-24 Thursday (heavy by default); 2026-12-25 Friday (heavy).
    private static readonly DateOnly Sunday = new(2026, 12, 20);
    private static readonly DateOnly Thursday = new(2026, 12, 24);

    private static readonly Household Home = CreateHome();

    private static Household CreateHome()
    {
        var h = Household.Create("בית");
        h.SetDays([new(60, false), new(60, false), new(60, false), new(60, false), new(120, true), new(150, true), new(15, false)]);
        return h;
    }
    private static readonly Guid H = Home.Id;

    private static HouseTask Acc(string name, int min, int days, bool must = false) =>
        HouseTask.CreateAccumulating(H, name, Category.Cleaning, min, Interval.Create(days, IntervalUnit.Day), must);

    private static CompletionIndex Done(params (HouseTask T, DateOnly D)[] c) => new(c.Select(x => (x.T.Id, x.D)));

    [Fact]
    public void Slot_task_enters_only_on_its_days_and_never_accumulates()
    {
        var dinner = HouseTask.CreateSlot(H, "ארוחת ערב", Category.Kitchen, 40, WeekDays.Sunday);
        var none = Done();

        Assert.Contains(DailyPlanner.Plan(Sunday, Energy.Mid, Home, [dinner], none).Items, i => i.Task == dinner);
        // Monday: not scheduled, and the missed Sunday is not carried over.
        Assert.Empty(DailyPlanner.Plan(Sunday.AddDays(1), Energy.Mid, Home, [dinner], none).Items);
    }

    [Fact]
    public void Accumulating_task_is_due_when_its_interval_has_passed_since_last_completion()
    {
        var vacuum = Acc("שאיבת אבק", 15, 3);
        var c = Done((vacuum, Sunday.AddDays(-2)));
        Assert.DoesNotContain(DailyPlanner.Plan(Sunday, Energy.Mid, Home, [vacuum], c).Items, i => i.Task == vacuum);

        c = Done((vacuum, Sunday.AddDays(-3)));
        Assert.Contains(DailyPlanner.Plan(Sunday, Energy.Mid, Home, [vacuum], c).Items, i => i.Task == vacuum);
    }

    [Fact]
    public void Missed_accumulating_task_keeps_waiting_and_grows_more_urgent()
    {
        var vacuum = Acc("שאיבת אבק", 15, 3);
        var c = Done((vacuum, Sunday.AddDays(-3)));
        Assert.Equal(1, DailyPlanner.Urgency(vacuum, Sunday, c));
        Assert.Equal(2, DailyPlanner.Urgency(vacuum, Sunday.AddDays(3), c));
    }

    [Fact]
    public void Capacity_limits_flexible_tasks_and_most_urgent_wins()
    {
        // Sunday capacity is 60 at mid energy.
        var a = Acc("A", 40, 7);
        var b = Acc("B", 40, 7);
        var c = Done((a, Sunday.AddDays(-7)), (b, Sunday.AddDays(-14)));

        var plan = DailyPlanner.Plan(Sunday, Energy.Mid, Home, [a, b], c);

        Assert.Equal([b], plan.Items.Select(i => i.Task));
        Assert.Equal(1, plan.DeferredCount);
    }

    [Fact]
    public void Low_energy_shrinks_capacity_but_keeps_must_tasks()
    {
        var bathroom = Acc("אמבטיה", 20, 7, must: true);
        var mop = Acc("רצפה", 20, 7);
        var c = Done((bathroom, Sunday.AddDays(-7)), (mop, Sunday.AddDays(-7)));

        var plan = DailyPlanner.Plan(Sunday, Energy.Low, Home, [bathroom, mop], c); // 60 * 0.45 = 27

        Assert.Equal(27, plan.CapacityMinutes);
        Assert.Equal([bathroom], plan.Items.Select(i => i.Task));
    }

    [Fact]
    public void Heavy_day_takes_only_slot_and_must_tasks_unless_energy_is_high()
    {
        var mop = Acc("רצפה", 5, 7);
        var bathroom = Acc("אמבטיה", 20, 7, must: true);
        var c = Done((mop, Thursday.AddDays(-7)), (bathroom, Thursday.AddDays(-7)));

        var mid = DailyPlanner.Plan(Thursday, Energy.Mid, Home, [mop, bathroom], c);
        Assert.True(mid.IsHeavyDay);
        Assert.Equal([bathroom], mid.Items.Select(i => i.Task));

        var high = DailyPlanner.Plan(Thursday, Energy.High, Home, [mop, bathroom], c);
        Assert.Contains(high.Items, i => i.Task == mop);
    }

    [Fact]
    public void Task_done_today_stays_in_the_list_marked_done()
    {
        var vacuum = Acc("שאיבת אבק", 15, 3);
        var c = Done((vacuum, Sunday.AddDays(-3)), (vacuum, Sunday));

        var item = Assert.Single(DailyPlanner.Plan(Sunday, Energy.Mid, Home, [vacuum], c).Items);
        Assert.True(item.IsDone);
    }

    [Fact]
    public void Shortest_pending_task_up_to_five_minutes_is_the_quick_win_and_comes_first_among_pending()
    {
        var big = Acc("גדולה", 30, 1, must: true);
        var small = Acc("קטנה", 5, 1);
        var plan = DailyPlanner.Plan(Sunday, Energy.Mid, Home, [big, small], Done());

        Assert.Equal(small, plan.Items[0].Task);
        Assert.True(plan.Items[0].IsQuickWin);
    }

    [Fact]
    public void Paused_tasks_never_enter()
    {
        var t = Acc("מושהית", 10, 1);
        t.SetPaused(true);
        Assert.Empty(DailyPlanner.Plan(Sunday, Energy.High, Home, [t], Done()).Items);
    }

    [Fact]
    public void Baseline_counts_as_last_completion_until_a_real_one_exists()
    {
        var t = HouseTask.CreateAccumulating(H, "מקרר", Category.Kitchen, 30, Interval.Create(1, IntervalUnit.Month),
            baseline: Sunday.AddDays(-10));
        Assert.Equal(10 / 30d, DailyPlanner.Urgency(t, Sunday, Done()));
        Assert.Equal(1 / 30d, DailyPlanner.Urgency(t, Sunday, Done((t, Sunday.AddDays(-1)))));
    }

    [Fact]
    public void Spread_baselines_put_about_one_in_interval_due_on_day_one()
    {
        var interval = Interval.Create(3, IntervalUnit.Day);
        var dueToday = Enumerable.Range(0, 300)
            .Select(i => DailyPlanner.SpreadBaseline(Sunday, interval, i))
            .Count(b => Sunday.DayNumber - b.DayNumber >= interval.ApproxDays);

        Assert.InRange(dueToday, 80, 120);
        Assert.All(Enumerable.Range(0, 50), i =>
            Assert.InRange(Sunday.DayNumber - DailyPlanner.SpreadBaseline(Sunday, interval, i).DayNumber, 1, 3));
    }

    private static Dictionary<Guid, bool> Add(params HouseTask[] t) => t.ToDictionary(x => x.Id, _ => true);
    private static Dictionary<Guid, bool> Remove(params HouseTask[] t) => t.ToDictionary(x => x.Id, _ => false);

    [Fact]
    public void As_needed_task_never_enters_by_itself_but_enters_when_added()
    {
        var laundry = HouseTask.CreateOnDemand(H, "כביסה", Category.Laundry, 15);
        Assert.Empty(DailyPlanner.Plan(Sunday, Energy.High, Home, [laundry], Done()).Items);

        var item = Assert.Single(DailyPlanner.Plan(Sunday, Energy.Mid, Home, [laundry], Done(), Add(laundry)).Items);
        Assert.True(item.IsManual);
        Assert.Equal(0, DailyPlanner.Urgency(laundry, Sunday, Done()));
    }

    [Fact]
    public void Added_task_enters_even_when_not_due_over_capacity_or_on_a_heavy_low_energy_day()
    {
        var fridge = Acc("מקרר", 200, 30);
        var c = Done((fridge, Thursday.AddDays(-2)));
        var plan = DailyPlanner.Plan(Thursday, Energy.Low, Home, [fridge], c, Add(fridge));
        Assert.Contains(plan.Items, i => i.Task == fridge && i.IsManual);
    }

    [Fact]
    public void Added_minutes_use_up_the_day_before_flexible_tasks()
    {
        var added = HouseTask.CreateOnDemand(H, "כביסה", Category.Laundry, 50);
        var mop = Acc("רצפה", 20, 7);
        var c = Done((mop, Sunday.AddDays(-7)));
        var plan = DailyPlanner.Plan(Sunday, Energy.Mid, Home, [added, mop], c, Add(added)); // 60 capacity
        Assert.Equal([added], plan.Items.Select(i => i.Task));
        Assert.Equal(1, plan.DeferredCount);
    }

    [Fact]
    public void Removed_task_leaves_the_day_is_listed_as_removed_and_is_not_counted_as_deferred()
    {
        var dinner = HouseTask.CreateSlot(H, "ארוחת ערב", Category.Kitchen, 40, WeekDays.Sunday);
        var mop = Acc("רצפה", 20, 7);
        var c = Done((mop, Sunday.AddDays(-7)));

        var plan = DailyPlanner.Plan(Sunday, Energy.Mid, Home, [dinner, mop], c, Remove(dinner, mop));

        Assert.Empty(plan.Items);
        Assert.Equal(0, plan.DeferredCount);
        Assert.Equal(2, plan.Removed.Count);
    }

    [Fact]
    public void Removed_task_that_was_already_done_stays_visible()
    {
        var dinner = HouseTask.CreateSlot(H, "ארוחת ערב", Category.Kitchen, 40, WeekDays.Sunday);
        var plan = DailyPlanner.Plan(Sunday, Energy.Mid, Home, [dinner], Done((dinner, Sunday)), Remove(dinner));
        Assert.True(Assert.Single(plan.Items).IsDone);
        Assert.Empty(plan.Removed);
    }

    [Fact]
    public void Removing_a_task_that_would_not_be_on_the_list_anyway_is_not_shown_as_removed()
    {
        var fridge = Acc("מקרר", 30, 30);
        var plan = DailyPlanner.Plan(Sunday, Energy.Mid, Home, [fridge], Done((fridge, Sunday.AddDays(-2))), Remove(fridge));
        Assert.Empty(plan.Removed);
    }

    [Fact]
    public void As_needed_task_done_today_stays_on_the_list()
    {
        var laundry = HouseTask.CreateOnDemand(H, "כביסה", Category.Laundry, 15);
        Assert.Single(DailyPlanner.Plan(Sunday, Energy.Mid, Home, [laundry], Done((laundry, Sunday))).Items);
    }

    [Fact]
    public void FitIn_picks_pending_items_that_fit_the_minutes()
    {
        var a = Acc("A", 5, 1, must: true);
        var b = Acc("B", 8, 1, must: true);
        var c = Acc("C", 4, 1, must: true);
        var plan = DailyPlanner.Plan(Sunday, Energy.Mid, Home, [a, b, c], Done());

        Assert.True(DailyPlanner.FitIn(plan, 10).Sum(i => i.Task.EstMinutes) <= 10);
    }
}

public class DomainRulesTests
{
    private static readonly Guid H = Guid.NewGuid();

    [Fact]
    public void Slot_task_needs_at_least_one_day()
        => Assert.Throws<DomainException>(() => HouseTask.CreateSlot(H, "x", Category.Other, 5, WeekDays.None));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Task_needs_a_name(string name)
        => Assert.Throws<DomainException>(() =>
            HouseTask.CreateAccumulating(H, name, Category.Other, 5, Interval.Create(1, IntervalUnit.Day)));

    [Fact]
    public void Household_needs_seven_days_within_limits()
    {
        var h = Household.Create("בית");
        Assert.Throws<DomainException>(() => h.SetDays([new(60, false)]));
        Assert.Throws<DomainException>(() => h.SetDays(Enumerable.Repeat(new DayProfile(700, false), 7).ToList()));
    }

    [Fact]
    public void Today_follows_the_household_time_zone()
    {
        var h = Household.Create("בית", "Asia/Jerusalem");
        // 23:30 UTC on the 20th is already the 21st in Jerusalem (UTC+2).
        Assert.Equal(new DateOnly(2026, 12, 21), h.Today(new DateTimeOffset(2026, 12, 20, 23, 30, 0, TimeSpan.Zero)));
    }
}
