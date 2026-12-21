using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SederBabayit.Application;
using SederBabayit.Infrastructure.Email;
using SederBabayit.Infrastructure.Persistence;

namespace SederBabayit.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection s, IConfiguration config)
    {
        s.AddDbContext<AppDbContext>(o => o.UseNpgsql(ConnectionString(config)).UseSnakeCaseNamingConvention());
        s.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        s.AddDataProtection().PersistKeysToDbContext<AppDbContext>().SetApplicationName("SederBabayit");

        s.AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 8;
                o.Password.RequireDigit = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.MaxFailedAccessAttempts = 8;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager();

        var smtp = config.GetSection("Smtp").Get<SmtpOptions>() ?? new SmtpOptions();
        s.AddSingleton(smtp);
        if (smtp.IsConfigured) s.AddSingleton<IEmailSender, SmtpEmailSender>();
        else s.AddSingleton<IEmailSender, LogEmailSender>();

        s.AddHostedService<DigestWorker>();
        return s;
    }

    /// <summary>
    /// Accepts a normal Npgsql connection string, or the postgres:// URL that
    /// Railway and most hosts provide in DATABASE_URL.
    /// </summary>
    public static string ConnectionString(IConfiguration config)
    {
        var url = config["DATABASE_URL"];
        if (string.IsNullOrWhiteSpace(url))
            return config.GetConnectionString("Default") ?? throw new InvalidOperationException("Set ConnectionStrings:Default or DATABASE_URL.");
        var u = new Uri(url);
        var userInfo = u.UserInfo.Split(':', 2);
        return $"Host={u.Host};Port={(u.Port > 0 ? u.Port : 5432)};Database={u.AbsolutePath.TrimStart('/')};" +
               $"Username={Uri.UnescapeDataString(userInfo[0])};Password={Uri.UnescapeDataString(userInfo.ElementAtOrDefault(1) ?? "")};" +
               "SSL Mode=Prefer";
    }
}

/// <summary>Checks every five minutes whether anyone's daily email is due.</summary>
public sealed class DigestWorker(IServiceScopeFactory scopes, ILogger<DigestWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), ct);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var sent = await scope.ServiceProvider.GetRequiredService<DigestService>().RunOnceAsync(ct);
                if (sent > 0) log.LogInformation("Sent {Count} daily emails", sent);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "Daily email run failed");
            }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
