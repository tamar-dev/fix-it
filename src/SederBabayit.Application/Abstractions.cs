using Microsoft.EntityFrameworkCore;
using SederBabayit.Domain;

namespace SederBabayit.Application;

public interface IAppDbContext
{
    DbSet<Household> Households { get; }
    DbSet<HouseTask> Tasks { get; }
    DbSet<Completion> Completions { get; }
    DbSet<UserProfile> Profiles { get; }
    DbSet<HouseholdInvite> Invites { get; }
    DbSet<DayOverride> DayOverrides { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string html, string text, CancellationToken ct);
}

/// <summary>Thrown for a missing resource or one outside the caller's household.</summary>
public sealed class NotFoundException(string message = "לא נמצא.") : Exception(message);

/// <summary>Thrown when a request conflicts with the current state.</summary>
public sealed class ConflictException(string message) : Exception(message);
