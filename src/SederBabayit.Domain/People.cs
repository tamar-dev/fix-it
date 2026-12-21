using System.Security.Cryptography;

namespace SederBabayit.Domain;

/// <summary>
/// A person in a household. Its Id is the sign-in account's id; the account
/// itself (password, lockout) lives in the identity store, not here.
/// </summary>
public sealed class UserProfile
{
    public string Id { get; private set; } = "";
    public Guid HouseholdId { get; private set; }
    public string DisplayName { get; private set; } = "";
    public string Email { get; private set; } = "";
    public bool ReminderEnabled { get; private set; }
    public TimeOnly ReminderTime { get; private set; } = new(20, 30);
    /// <summary>Household-local day the last daily email went out, so it is sent once a day.</summary>
    public DateOnly? LastReminderOn { get; private set; }

    private UserProfile() { }

    public static UserProfile Create(string id, Guid householdId, string displayName, string email)
    {
        var p = new UserProfile { Id = id, HouseholdId = householdId, Email = email.Trim() };
        p.Rename(displayName);
        return p;
    }

    public void Rename(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length is 0 or > 40) throw new DomainException("השם חייב להכיל 1 עד 40 תווים.");
        DisplayName = name;
    }

    public void SetReminder(bool enabled, TimeOnly time)
    {
        ReminderEnabled = enabled;
        ReminderTime = new TimeOnly(time.Hour, time.Minute);
    }

    public void MarkReminderSent(DateOnly day) => LastReminderOn = day;
}

public sealed class HouseholdInvite
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public string Code { get; private set; } = "";
    public Guid HouseholdId { get; private set; }
    public string CreatedByUserId { get; private set; } = "";
    public DateTimeOffset ExpiresAt { get; private set; }

    private HouseholdInvite() { }

    public static HouseholdInvite Create(Guid householdId, string userId, DateTimeOffset now) => new()
    {
        // 80 bits, URL-safe, no look-alike characters.
        Code = RandomNumberGenerator.GetString("abcdefghjkmnpqrstuvwxyz23456789", 16),
        HouseholdId = householdId,
        CreatedByUserId = userId,
        ExpiresAt = now + Lifetime
    };

    public bool IsValid(DateTimeOffset now) => now < ExpiresAt;
}
