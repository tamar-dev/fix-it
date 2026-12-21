using System.Text.Json;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using SederBabayit.Application;
using SederBabayit.Domain;

namespace SederBabayit.Infrastructure.Persistence;

/// <summary>Sign-in account. Everything about the person besides credentials is in <see cref="UserProfile"/>.</summary>
public sealed class AppUser : IdentityUser;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser>(options), IAppDbContext, IDataProtectionKeyContext
{
    public DbSet<Household> Households => Set<Household>();
    public DbSet<HouseTask> Tasks => Set<HouseTask>();
    public DbSet<Completion> Completions => Set<Completion>();
    public DbSet<UserProfile> Profiles => Set<UserProfile>();
    public DbSet<HouseholdInvite> Invites => Set<HouseholdInvite>();
    public DbSet<DayOverride> DayOverrides => Set<DayOverride>();
    /// <summary>Cookie-encryption keys, kept in the database so sign-ins survive redeploys.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<Household>(e =>
        {
            e.ToTable("households");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.TimeZoneId).HasMaxLength(64);
            var json = JsonSerializerOptions.Default;
            e.Property(x => x.Days).HasColumnType("jsonb").HasConversion(
                v => JsonSerializer.Serialize(v, json),
                v => JsonSerializer.Deserialize<List<DayProfile>>(v, json) ?? Household.DefaultDays(),
                new ValueComparer<List<DayProfile>>((a, c) => a!.SequenceEqual(c!), v => v.Aggregate(0, HashCode.Combine), v => v.ToList()));
        });

        b.Entity<HouseTask>(e =>
        {
            e.ToTable("tasks");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(80);
            e.Ignore(x => x.Interval);
            e.Property<int?>("_intervalValue").HasColumnName("interval_value");
            e.Property<IntervalUnit?>("_intervalUnit").HasColumnName("interval_unit");
            e.HasIndex(x => x.HouseholdId);
            e.HasOne<Household>().WithMany().HasForeignKey(x => x.HouseholdId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Completion>(e =>
        {
            e.ToTable("completions");
            e.HasKey(x => x.Id);
            e.Property(x => x.CompletedByUserId).HasMaxLength(64);
            e.HasIndex(x => new { x.TaskId, x.Date }).IsUnique();
            e.HasIndex(x => new { x.HouseholdId, x.Date });
            e.HasOne<HouseTask>().WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<DayOverride>(e =>
        {
            e.ToTable("day_overrides");
            e.HasKey(x => x.Id);
            e.Property(x => x.ByUserId).HasMaxLength(64);
            e.HasIndex(x => new { x.TaskId, x.Date }).IsUnique();
            e.HasIndex(x => new { x.HouseholdId, x.Date });
            e.HasOne<HouseTask>().WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<UserProfile>(e =>
        {
            e.ToTable("profiles");
            e.HasKey(x => x.Id);
            e.Property(x => x.DisplayName).HasMaxLength(40);
            e.Property(x => x.Email).HasMaxLength(256);
            e.HasIndex(x => x.HouseholdId);
            e.HasOne<AppUser>().WithOne().HasForeignKey<UserProfile>(x => x.Id).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Household>().WithMany().HasForeignKey(x => x.HouseholdId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<HouseholdInvite>(e =>
        {
            e.ToTable("invites");
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(32);
            e.HasOne<Household>().WithMany().HasForeignKey(x => x.HouseholdId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
