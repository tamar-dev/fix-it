using SederBabayit.Domain;

namespace SederBabayit.Application.Library;

/// <summary>One suggested task. Either <see cref="Interval"/> or <see cref="Days"/> is set.</summary>
public sealed record LibraryItem(
    string Key, Category Category, string Name, int EstMinutes,
    Interval? Interval, WeekDays Days, bool SelectedByDefault, bool IsMust)
{
    public TaskKind Kind => Interval is null ? TaskKind.Slot : TaskKind.Accumulating;
}

public static class TaskLibrary
{
    private const WeekDays SunToThu = WeekDays.Sunday | WeekDays.Monday | WeekDays.Tuesday | WeekDays.Wednesday | WeekDays.Thursday;
    private const WeekDays SunToFri = SunToThu | WeekDays.Friday;

    private static LibraryItem Acc(string key, Category c, string name, int min, int n, IntervalUnit u, bool on = true, bool must = false)
        => new(key, c, name, min, new Interval(n, u), WeekDays.None, on, must);

    private static LibraryItem Slot(string key, Category c, string name, int min, WeekDays days, bool on = true, bool must = false)
        => new(key, c, name, min, null, days, on, must);

    public static IReadOnlyList<LibraryItem> Items { get; } =
    [
        Slot("dinner", Category.Kitchen, "בישול ארוחת ערב", 40, SunToThu, must: true),
        Slot("dishes", Category.Kitchen, "הדחת כלים", 15, WeekDays.All),
        Slot("counters", Category.Kitchen, "ניקוי שולחן ומשטחים", 5, SunToFri),
        Acc("stove", Category.Kitchen, "ניקוי כיריים", 15, 1, IntervalUnit.Week),
        Acc("microwave", Category.Kitchen, "ניקוי מיקרוגל", 10, 2, IntervalUnit.Week),
        Acc("fridge", Category.Kitchen, "ניקוי המקרר", 30, 1, IntervalUnit.Month),
        Acc("oven", Category.Kitchen, "ניקוי תנור", 40, 3, IntervalUnit.Month),
        Acc("pantry", Category.Kitchen, "סידור המזווה", 40, 3, IntervalUnit.Month, on: false),

        Acc("whites", Category.Laundry, "כביסה לבנה – הפעלה ותלייה", 15, 3, IntervalUnit.Day),
        Acc("colors", Category.Laundry, "כביסה צבעונית – הפעלה ותלייה", 15, 3, IntervalUnit.Day),
        Acc("fold", Category.Laundry, "קיפול והחזרה לארונות", 15, 3, IntervalUnit.Day),
        Acc("towels", Category.Laundry, "כביסת מגבות", 10, 1, IntervalUnit.Week),
        Acc("ironing", Category.Laundry, "גיהוץ", 30, 1, IntervalUnit.Week, on: false),
        Acc("curtains", Category.Laundry, "כביסת וילונות", 45, 6, IntervalUnit.Month),

        Acc("vacuum", Category.Cleaning, "שאיבת אבק", 15, 3, IntervalUnit.Day),
        Acc("mop", Category.Cleaning, "שטיפת רצפה", 20, 1, IntervalUnit.Week),
        Acc("bathroom", Category.Cleaning, "ניקוי שירותים ואמבטיה", 20, 1, IntervalUnit.Week, must: true),
        Acc("mirrors", Category.Cleaning, "ניקוי מראות", 10, 1, IntervalUnit.Week, on: false),
        Acc("dust", Category.Cleaning, "ניקוי אבק מרהיטים", 20, 2, IntervalUnit.Week),
        Acc("windows", Category.Cleaning, "ניקוי חלונות", 45, 3, IntervalUnit.Month),
        Acc("ac", Category.Cleaning, "ניקוי מזגנים ומאווררים", 30, 6, IntervalUnit.Month),

        Acc("toys", Category.Kids, "סידור צעצועים", 10, 2, IntervalUnit.Day),
        Acc("sheets", Category.Kids, "החלפת מצעים", 25, 2, IntervalUnit.Week),
        Acc("closets", Category.Kids, "סידור ארונות בגדים", 60, 3, IntervalUnit.Month),
        Acc("outgrown", Category.Kids, "מיון בגדים שהתקטנו", 60, 6, IntervalUnit.Month, on: false),

        Acc("shoes", Category.Entry, "סידור נעליים בכניסה", 5, 2, IntervalUnit.Day),
        Acc("mail", Category.Entry, "פינוי דואר וניירת", 10, 1, IntervalUnit.Week),
        Acc("doors", Category.Entry, "ניקוי דלתות וידיות", 30, 1, IntervalUnit.Month),
        Acc("switches", Category.Entry, "ניקוי מתגי חשמל", 10, 1, IntervalUnit.Month, on: false),

        Acc("trash", Category.Other, "הוצאת זבל", 5, 1, IntervalUnit.Day),
        Acc("plants", Category.Other, "השקיית עציצים", 5, 3, IntervalUnit.Day, on: false),
        Slot("shabbat-living", Category.Other, "סידור הסלון לשבת", 20, WeekDays.Friday),
    ];

    public static LibraryItem? Find(string key) => Items.FirstOrDefault(i => i.Key == key);
}
