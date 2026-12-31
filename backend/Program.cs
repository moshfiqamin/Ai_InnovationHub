// ============================================================
// FILE   : Program.cs
// LAYER  : Application entry point / composition root
// PURPOSE: Wires everything together — database, authentication,
//          CORS, dependency injection and the HTTP pipeline.
// MODULES SERVED: M1 (Authentication), M3 (Dashboard)
// ============================================================
using AiInnovationHub.Api.Data;
using AiInnovationHub.Api.Models.DTOs;
using AiInnovationHub.Api.Security;
using AiInnovationHub.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ============================================================
// 1. DATABASE — EF Core + PostgreSQL  (Model layer)
// ============================================================
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

// ============================================================
// 2. APPLICATION SERVICES (dependency injection)
// Registered against interfaces so implementations can be swapped
// without touching controllers (NFR8, NFR11).
// ============================================================
builder.Services.AddScoped<ITwoFactorService, TwoFactorService>();  // second login step

// ---- SECURITY (CSE447) ----
// Singletons: the unlocked keys are held in memory once per process.
builder.Services.AddSingleton<KeyManager>();
builder.Services.AddSingleton<IntegrityMac>();
builder.Services.AddSingleton<FieldCipher>();
builder.Services.AddSingleton<FileVault>();
builder.Services.AddScoped<EncryptedDataMaintenance>();

builder.Services.AddScoped<IDashboardService, DashboardService>();  // M3
builder.Services.AddScoped<IFeedService, FeedService>();            // M4
builder.Services.AddScoped<IIdeaService, IdeaService>();            // M5
builder.Services.AddScoped<IProjectService, ProjectService>();      // M6
builder.Services.AddScoped<ICommunityService, CommunityService>();  // M7
builder.Services.AddScoped<ISearchService, SearchService>();        // M8  F6
builder.Services.AddScoped<IChallengeService, ChallengeService>();  // M9
builder.Services.AddScoped<IEngagementService, EngagementService>();// M10
builder.Services.AddScoped<IAnalyticsService, AnalyticsService>();  // M11
builder.Services.AddScoped<INotificationService, NotificationService>(); // M12
builder.Services.AddScoped<IProfileService, ProfileService>();      // M13
builder.Services.AddScoped<IBadgeService, BadgeService>();          // M13 F16
builder.Services.AddScoped<IAdminService, AdminService>();          // M14
builder.Services.AddScoped<IModerationService, ModerationService>();// M14 F20

// ---- AI PROVIDERS ----
// Both concrete providers are registered with their own HttpClient, then
// ResilientAiProvider composes them: Gemini first, Groq on failure.
// Everything downstream depends only on IAiProvider (NFR11).
builder.Services.AddHttpClient<GeminiAiProvider>();
builder.Services.AddHttpClient<GroqAiProvider>();
builder.Services.AddScoped<IAiProvider, ResilientAiProvider>();

// ============================================================
// 3. AUTHENTICATION AND AUTHORISATION (CSE447 requirements 11, 12)
// Sessions live on the server; the browser holds only an HttpOnly
// cookie. AccessControl decides what each role may do.
// ============================================================
builder.Services.AddScoped<SessionManager>();
builder.Services.AddAuthentication(SessionAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(SessionAuthenticationHandler.SchemeName, null);
builder.Services.AddAccessControl();

// ============================================================
// 4. CORS — allow the Vite dev server to call this API
// ============================================================
const string DevCors = "DevCors";
builder.Services.AddCors(options =>
{
    options.AddPolicy(DevCors, policy =>
        policy.WithOrigins("http://localhost:5173", "http://127.0.0.1:5173")
              .AllowAnyHeader()
              .AllowAnyMethod());
});

// ============================================================
// 5. CONTROLLERS + OpenAPI
// ============================================================
builder.Services.AddControllers(options => options.Filters.Add<IntegrityFilter>());
builder.Services.AddEndpointsApiExplorer();

// ---- CONSISTENT VALIDATION ERRORS (NFR6) ----
// By default [ApiController] returns RFC9110 problem+json with an "errors"
// dictionary, which does not match the { "message": "..." } shape the React
// layer reads via err.response.data.message. Overriding the factory means a
// failed [Required]/[MinLength] check surfaces its real message in the UI
// instead of a generic fallback.
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var firstError = context.ModelState
            .Where(entry => entry.Value?.Errors.Count > 0)
            .SelectMany(entry => entry.Value!.Errors)
            .Select(error => error.ErrorMessage)
            .FirstOrDefault(msg => !string.IsNullOrWhiteSpace(msg))
            ?? "Please check the form and try again.";

        return new BadRequestObjectResult(new ErrorResponse(firstError));
    };
});

var app = builder.Build();

// ---- CRYPTOGRAPHY RULES (CSE447 requirements 9 and 10) ----
// The server refuses to start if either rule is broken.
AlgorithmPolicy.RequireTwoAlgorithms();
AsymmetricOnlyPolicy.VerifyAssignments();
AsymmetricOnlyPolicy.VerifyCode(typeof(Program).Assembly);

// ============================================================
// 6. AUTO-MIGRATE THE DATABASE ON STARTUP
// Applies any pending EF Core migrations so the developer does not
// have to run 'dotnet ef database update' by hand each time.
// ============================================================
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    try
    {
        db.Database.Migrate();
        app.Logger.LogInformation("Database is up to date.");

        // Load (or on first run create) the encryption keys, encrypt rows
        // that are not protected yet, and check every integrity tag.
        app.Services.GetRequiredService<KeyManager>().InitializeAsync().GetAwaiter().GetResult();
        scope.ServiceProvider.GetRequiredService<EncryptedDataMaintenance>()
             .PrepareAsync().GetAwaiter().GetResult();

        // Seed the F16 badge catalogue if it is missing (idempotent).
        var badges = scope.ServiceProvider.GetRequiredService<IBadgeService>();
        badges.SeedAsync().GetAwaiter().GetResult();
        app.Logger.LogInformation("Badge catalogue seeded.");
    }
    catch (Exception ex) when (ex is not KeyManagementException)   // wrong or missing master key: stop
    {
        // Do not crash the API if Postgres is down — log clearly instead (NFR10).
        app.Logger.LogError(ex, "Database migration failed. Is PostgreSQL running?");
    }
}

// ============================================================
// MAINTENANCE COMMANDS — run, print the result, and exit.
//   dotnet run -- make-admin you@example.com
//   dotnet run -- reset-2fa  you@example.com    (lost phone)
// E-mails are encrypted, so these replace hand-written SQL.
// ============================================================
if (args is ["make-admin" or "reset-2fa", var targetEmail])
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var index = app.Services.GetRequiredService<FieldCipher>().EmailIndex(targetEmail);
    var user = db.Users.FirstOrDefault(u => u.EmailIndex == index);
    if (user is null)
    {
        Console.Error.WriteLine($"No account uses {targetEmail}.");
        Environment.ExitCode = 1;
        return;
    }

    if (args[0] == "make-admin") user.Role = "Admin";
    else { user.TwoFactorEnabled = false; user.TotpSecret = null; user.CodeLockedUntil = null; user.FailedCodeCount = 0; }
    db.SaveChanges();
    db.UserSessions.Where(s => s.UserId == user.Id).ExecuteDelete();   // sign in again with the new rights
    Console.WriteLine(args[0] == "make-admin"
        ? $"{targetEmail} is now an Admin and must sign in again."
        : $"{targetEmail} will set up a new authenticator at the next login.");
    return;
}

// ============================================================
// 7. HTTP PIPELINE — order matters
// ============================================================
// ---- TAMPERED DATA (requirement 8) ----
// Details go to the log. The client only learns that the data was refused.
app.Use(async (context, next) =>
{
    try { await next(); }
    catch (IntegrityException ex) when (!context.Response.HasStarted)
    {
        app.Logger.LogError("INTEGRITY: {Message} ({Path})", ex.Message, context.Request.Path);
        context.Response.StatusCode = StatusCodes.Status409Conflict;
        await context.Response.WriteAsJsonAsync(new ErrorResponse(IntegrityException.ClientMessage));
    }
});

// Private data must not stay in a browser or proxy cache.
app.Use((context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    return next();
});

app.UseCors(DevCors);
app.UseAuthentication();   // who are you?  (must come before authorization)
app.UseMiddleware<CsrfMiddleware>();   // did our own page send this?
app.UseAuthorization();    // are you allowed?
app.MapControllers();

// Simple health endpoint so you can confirm the API is alive in a browser.
app.MapGet("/api/health", () => Results.Ok(new
{
    status = "ok",
    service = "AI_InnovationHub API",
    modules = new[] { "M1 Auth", "M2 Landing", "M3 Dashboard", "M4 Feed", "M5 Ideas", "M6 Projects",
                      "M7 Community", "M8 AI", "M9 Challenges", "M10 Mentor/Investor",
                      "M11 Analytics", "M12 Notifications", "M13 Profile", "M14 Admin" },
    time = DateTime.UtcNow,
})).AllowAnonymous();

app.Run();
