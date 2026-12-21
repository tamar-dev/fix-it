using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SederBabayit.Application;
using SederBabayit.Domain;
using SederBabayit.Infrastructure;
using SederBabayit.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// Railway (and most hosts) say which port to listen on.
if (Environment.GetEnvironmentVariable("PORT") is { } port) builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(new AppOptions(builder.Configuration["PublicUrl"] ?? "http://localhost:5080"));
builder.Services.AddScoped<HomeService>();
builder.Services.AddScoped<DigestService>();
builder.Services.AddHttpContextAccessor();
// The signed-in user and their household, loaded once per request (see the middleware below).
builder.Services.AddScoped(sp => sp.GetRequiredService<IHttpContextAccessor>().HttpContext?.Items["caller"] as Caller
    ?? throw new UnauthorizedAccessException());

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
});

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "seder.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromDays(60);
    o.SlidingExpiration = true;
    // An API answers 401/403; it never redirects to a login page.
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("auth", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.AddProblemDetails();
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler(e => e.Run(async ctx =>
{
    var ex = ctx.Features.Get<IExceptionHandlerFeature>()?.Error;
    var (status, msg) = ex switch
    {
        DomainException d => (400, d.Message),
        NotFoundException n => (404, n.Message),
        ConflictException c => (409, c.Message),
        BadHttpRequestException => (400, "הבקשה לא תקינה."),
        UnauthorizedAccessException => (401, "צריך להיכנס מחדש."),
        _ => (500, "משהו השתבש בשרת. נסו שוב בעוד רגע.")
    };
    ctx.Response.StatusCode = status;
    await Results.Problem(detail: msg, statusCode: status).ExecuteAsync(ctx);
}));

// CSRF guard for cookie auth: browsers cannot add a custom header to a
// cross-site request without a CORS preflight, which this API never allows.
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method)
        && ctx.Request.Headers["X-Seder"] != "1")
    {
        ctx.Response.StatusCode = 400;
        await ctx.Response.WriteAsync("missing X-Seder header");
        return;
    }
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = c =>
    {
        // Hashed build files never change; everything else must be re-checked (index.html, sw.js, manifest).
        c.Context.Response.Headers.CacheControl = c.Context.Request.Path.StartsWithSegments("/assets")
            ? "public, max-age=31536000, immutable" : "no-cache";
    }
});
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.Use(async (ctx, next) =>
{
    if (ctx.User.Identity?.IsAuthenticated == true && ctx.User.FindFirstValue(ClaimTypes.NameIdentifier) is { } uid)
    {
        var db = ctx.RequestServices.GetRequiredService<AppDbContext>();
        var hh = await db.Profiles.Where(p => p.Id == uid).Select(p => (Guid?)p.HouseholdId).FirstOrDefaultAsync(ctx.RequestAborted);
        if (hh is { } h) ctx.Items["caller"] = new Caller(uid, h);
        else if (ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Path.StartsWithSegments("/api/auth"))
        {
            ctx.Response.StatusCode = 401; // account without a profile: treat as signed out
            return;
        }
    }
    await next();
});

app.MapGet("/healthz", () => Results.Ok("ok"));

var api = app.MapGroup("/api");

// ---- auth ---------------------------------------------------------------------

api.MapPost("/auth/register", async (RegisterInput input, UserManager<AppUser> users, SignInManager<AppUser> signIn,
    AppDbContext db, TimeProvider clock, CancellationToken ct) =>
{
    var email = (input.Email ?? "").Trim();
    Household? household = null;
    if (!string.IsNullOrWhiteSpace(input.InviteCode))
    {
        var invite = await db.Invites.FirstOrDefaultAsync(i => i.Code == input.InviteCode.Trim(), ct);
        if (invite is null || !invite.IsValid(clock.GetUtcNow())) throw new DomainException("ההזמנה לא תקפה. בקשו קישור חדש.");
        household = await db.Households.FirstAsync(h => h.Id == invite.HouseholdId, ct);
    }

    await using var tx = await db.Database.BeginTransactionAsync(ct);
    household ??= Household.Create(input.HouseholdName ?? "");
    var profileCheck = UserProfile.Create("x", household.Id, input.DisplayName ?? "", email); // validates the name before creating the account
    if (db.Entry(household).State == EntityState.Detached) db.Households.Add(household);
    await db.SaveChangesAsync(ct);

    var user = new AppUser { UserName = email, Email = email };
    var result = await users.CreateAsync(user, input.Password ?? "");
    if (!result.Succeeded) throw new DomainException(IdentityErrors.Hebrew(result));
    db.Profiles.Add(UserProfile.Create(user.Id, household.Id, profileCheck.DisplayName, email));
    await db.SaveChangesAsync(ct);
    await tx.CommitAsync(ct);

    await signIn.SignInAsync(user, isPersistent: true);
    return Results.NoContent();
}).RequireRateLimiting("auth");

api.MapPost("/auth/login", async (LoginInput input, SignInManager<AppUser> signIn) =>
{
    var r = await signIn.PasswordSignInAsync((input.Email ?? "").Trim(), input.Password ?? "", isPersistent: true, lockoutOnFailure: true);
    if (r.IsLockedOut) throw new DomainException("יותר מדי ניסיונות. נסו שוב בעוד כמה דקות.");
    if (!r.Succeeded) throw new DomainException("האימייל או הסיסמה לא נכונים.");
    return Results.NoContent();
}).RequireRateLimiting("auth");

api.MapPost("/auth/logout", async (SignInManager<AppUser> signIn) => { await signIn.SignOutAsync(); return Results.NoContent(); });

// ---- signed-in API ---------------------------------------------------------------

var my = api.MapGroup("").RequireAuthorization();

my.MapGet("/me", (Caller c, HomeService s, CancellationToken ct) => s.MeAsync(c, ct));
my.MapPut("/me/reminder", async (ReminderInput i, Caller c, HomeService s, CancellationToken ct) => { await s.UpdateReminderAsync(c, i, ct); return Results.NoContent(); });
my.MapPut("/household", async (HouseholdInput i, Caller c, HomeService s, CancellationToken ct) => { await s.UpdateHouseholdAsync(c, i, ct); return Results.NoContent(); });
my.MapGet("/household/members", (Caller c, HomeService s, CancellationToken ct) => s.MembersAsync(c, ct));
my.MapPost("/household/invites", (Caller c, HomeService s, CancellationToken ct) => s.CreateInviteAsync(c, ct));

my.MapGet("/library", () => HomeService.Library());
my.MapPost("/onboarding", async (OnboardingInput i, Caller c, HomeService s, CancellationToken ct) => { await s.OnboardAsync(c, i, ct); return Results.NoContent(); });

my.MapGet("/today", (string? energy, Caller c, HomeService s, CancellationToken ct) =>
    s.TodayAsync(c, Enum.TryParse<Energy>(energy, ignoreCase: true, out var e) && Enum.IsDefined(e) ? e : Energy.Mid, ct));

my.MapGet("/tasks", (Caller c, HomeService s, CancellationToken ct) => s.TasksAsync(c, ct));
my.MapPost("/tasks", (TaskInput i, Caller c, HomeService s, CancellationToken ct) => s.CreateTaskAsync(c, i, ct));
my.MapPut("/tasks/{id:guid}", (Guid id, TaskInput i, Caller c, HomeService s, CancellationToken ct) => s.UpdateTaskAsync(c, id, i, ct));
my.MapPut("/tasks/{id:guid}/paused", async (Guid id, PausedInput i, Caller c, HomeService s, CancellationToken ct) => { await s.SetPausedAsync(c, id, i.Paused, ct); return Results.NoContent(); });
my.MapDelete("/tasks/{id:guid}", async (Guid id, Caller c, HomeService s, CancellationToken ct) => { await s.DeleteTaskAsync(c, id, ct); return Results.NoContent(); });
my.MapPost("/tasks/{id:guid}/completions/{date}", async (Guid id, DateOnly date, Caller c, HomeService s, CancellationToken ct) => { await s.CompleteAsync(c, id, date, ct); return Results.NoContent(); });
// Hand changes to a day's list: add / remove / restore (back to automatic).
my.MapPost("/days/{date}/tasks/{id:guid}/{action}", async (DateOnly date, Guid id, string action, Caller c, HomeService s, CancellationToken ct) =>
{
    if (!Enum.TryParse<HomeService.DayAction>(action, ignoreCase: true, out var a) || !Enum.IsDefined(a)) return Results.NotFound();
    await s.ChangeDayAsync(c, id, date, a, ct);
    return Results.NoContent();
});
my.MapDelete("/tasks/{id:guid}/completions/{date}", async (Guid id, DateOnly date, Caller c, HomeService s, CancellationToken ct) => { await s.UncompleteAsync(c, id, date, ct); return Results.NoContent(); });

api.MapFallback(() => Results.NotFound());
app.MapFallbackToFile("index.html");

using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.Run();

// ---- request types ------------------------------------------------------------------

record RegisterInput(string? Email, string? Password, string? DisplayName, string? HouseholdName, string? InviteCode);
record LoginInput(string? Email, string? Password);
record PausedInput(bool Paused);

static class IdentityErrors
{
    public static string Hebrew(IdentityResult r) => r.Errors.First().Code switch
    {
        "DuplicateUserName" or "DuplicateEmail" => "כבר יש חשבון עם האימייל הזה. אפשר להיכנס.",
        "InvalidEmail" or "InvalidUserName" => "כתובת האימייל לא תקינה.",
        "PasswordTooShort" => "הסיסמה צריכה להכיל לפחות 8 תווים.",
        _ => "לא הצלחנו ליצור את החשבון. בדקו את הפרטים ונסו שוב."
    };
}

public partial class Program;
