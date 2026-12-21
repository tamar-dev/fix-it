using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SederBabayit.Application.Planning;
using SederBabayit.Domain;

namespace SederBabayit.Application;

public sealed record AppOptions(string PublicUrl);

/// <summary>
/// Sends each member who asked for it one email a day, at their chosen
/// household-local time, with tomorrow's plan. Safe to run as often as you
/// like: a member is emailed at most once per local day, and only within a
/// window after their time, so a restart at night does not send late mail.
/// </summary>
public sealed class DigestService(IAppDbContext db, HomeService home, IEmailSender mail, TimeProvider clock,
    AppOptions options, ILogger<DigestService> log)
{
    public static readonly TimeSpan SendWindow = TimeSpan.FromHours(3);

    private static readonly Dictionary<Category, string> Emoji = new()
    {
        [Category.Kitchen] = "🍽️", [Category.Laundry] = "🧺", [Category.Cleaning] = "🧹",
        [Category.Kids] = "🧸", [Category.Entry] = "🚪", [Category.Other] = "✨"
    };

    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var profiles = await db.Profiles.Where(p => p.ReminderEnabled).ToListAsync(ct);
        var households = await db.Households.Where(h => profiles.Select(p => p.HouseholdId).Contains(h.Id)).ToDictionaryAsync(h => h.Id, ct);
        var sent = 0;

        foreach (var p in profiles)
        {
            if (!households.TryGetValue(p.HouseholdId, out var h) || !h.IsOnboarded) continue;
            var local = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(h.TimeZoneId));
            var today = DateOnly.FromDateTime(local.DateTime);
            var since = TimeOnly.FromDateTime(local.DateTime).ToTimeSpan() - p.ReminderTime.ToTimeSpan();
            if (p.LastReminderOn == today || since < TimeSpan.Zero || since > SendWindow) continue;

            try
            {
                var plan = await home.TomorrowAsync(h, today, ct);
                var (subject, html, text) = Compose(p.DisplayName, plan);
                await mail.SendAsync(p.Email, subject, html, text, ct);
                p.MarkReminderSent(today);
                await db.SaveChangesAsync(ct);
                sent++;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // One bad address must not stop the others; the next run retries within the window.
                log.LogWarning(e, "Daily email to user {UserId} failed", p.Id);
            }
        }
        return sent;
    }

    public (string Subject, string Html, string Text) Compose(string name, DailyPlan plan)
    {
        var dayNames = new[] { "ראשון", "שני", "שלישי", "רביעי", "חמישי", "שישי", "שבת" };
        var day = dayNames[(int)plan.Date.DayOfWeek];
        var items = plan.Items.Where(i => !i.IsDone).ToList();
        var minutes = items.Sum(i => i.Task.EstMinutes);
        var subject = items.Count == 0 ? $"מחר, יום {day}: אין משימות. ערב חופשי!" : $"מחר, יום {day}: {items.Count} משימות, כ־{minutes} דקות";
        var url = options.PublicUrl.TrimEnd('/');
        Func<string, string> enc = v => WebUtility.HtmlEncode(v);

        var text = new StringBuilder($"ערב טוב {name},\n\n");
        var html = new StringBuilder($"""
            <div dir="rtl" lang="he" style="font-family:Arial,sans-serif;font-size:16px;color:#2B2540;max-width:520px;margin:auto;line-height:1.5">
            <p style="font-size:18px">ערב טוב {enc(name)},</p>
            """);

        if (items.Count == 0)
        {
            text.Append("למחר אין משימות. מגיע לך לנוח.\n");
            html.Append("<p>למחר אין משימות. מגיע לך לנוח.</p>");
        }
        else
        {
            var heavy = plan.IsHeavyDay ? " מחר יום עמוס, אז נשארו רק המשימות החשובות." : "";
            text.Append($"זה מה שמחכה מחר, יום {day} (כ־{minutes} דקות):{heavy}\n\n");
            html.Append($"<p>זה מה שמחכה מחר, יום {day} (כ־{minutes} דקות).{enc(heavy)}</p><table role=\"presentation\" style=\"border-collapse:collapse;width:100%\">");
            foreach (var i in items)
            {
                var must = i.Task.IsMust ? " · חובה" : "";
                text.Append($"{Emoji[i.Task.Category]} {i.Task.Name} – {i.Task.EstMinutes} דק׳{must}\n");
                html.Append($"<tr><td style=\"padding:8px 0;border-bottom:1px solid #ECE4D8\">{Emoji[i.Task.Category]} <b>{enc(i.Task.Name)}</b></td>" +
                            $"<td style=\"padding:8px 0;border-bottom:1px solid #ECE4D8;text-align:left;color:#655E7A;white-space:nowrap\">{i.Task.EstMinutes} דק׳{must}</td></tr>");
            }
            html.Append("</table>");
        }

        text.Append($"\nלרשימה המלאה: {url}\n\nכדי להפסיק את המיילים האלה: הגדרות ← תזכורת יומית במייל.\n");
        html.Append($"""
            <p style="margin-top:20px"><a href="{enc(url)}" style="background:#5B4BDB;color:#fff;padding:12px 20px;border-radius:12px;text-decoration:none;font-weight:bold">לרשימה המלאה</a></p>
            <p style="color:#655E7A;font-size:13px;margin-top:24px">כדי להפסיק את המיילים האלה: הגדרות ← תזכורת יומית במייל.</p></div>
            """);
        return (subject, html.ToString(), text.ToString());
    }
}
