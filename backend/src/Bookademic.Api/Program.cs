using Bookademic.Api.Infrastructure;
using Bookademic.Booking.Core;
using Bookademic.Identity;
using Bookademic.Lab;
using Bookademic.OfficeHours;
using Bookademic.SharedKernel.Persistence;

var builder = WebApplication.CreateBuilder(args);

// ---- cross-cutting (Mürsel) -------------------------------------------------------------------
builder.Services.AddSingleton(TimeProvider.System);
builder.Services
    .AddControllers()
    // R3: enums only by name in JSON, query and route (Infrastructure/StrictEnumBinding.cs)
    .AddStrictEnums()
    // the controllers live in the module projects
    .AddApplicationPart(typeof(IdentityModule).Assembly)
    .AddApplicationPart(typeof(BookingModule).Assembly)
    .AddApplicationPart(typeof(LabModule).Assembly)
    .AddApplicationPart(typeof(OfficeHoursModule).Assembly);
builder.Services.AddBookademicProblemDetails();
builder.Services.AddBookademicAuth();
builder.Services.AddBookademicLoginRateLimit();   // ADR-0006
builder.Services.AddBookademicPersistence();
builder.Services.AddCors(o => o.AddPolicy("web", p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173"])
    .AllowAnyHeader()
    .AllowAnyMethod()));
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

// ---- modules: one line each, nothing else is added here ----------------------------------------
builder.Services.AddIdentityModule();      // M1 – Mehmet
builder.Services.AddBookingModule();       // M2 – Mürsel, Sıla
builder.Services.AddLabModule();           // M3 – Melih, Sıla
builder.Services.AddOfficeHoursModule();   // M4 – Emir, Mirac

var app = builder.Build();

AuthSetup.EnsureSigningKey(app.Configuration);

// Creates/updates the tables from each module's Persistence/Sql/*.sql files and, only where
// Database:ApplySeedData is true (Development, docker compose), loads Persistence/Seed/*.sql (see README).
if (app.Configuration.GetValue("Database:ApplySqlOnStartup", true))
    await app.Services.ApplySqlScriptsAsync(includeSeedData: app.Configuration.GetValue("Database:ApplySeedData", false));

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors("web");
app.UseRateLimiter();   // after CORS, so the browser can also read a 429
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health").AllowAnonymous();

app.MapControllers();   // every controller: [Route(ApiRoutes.Prefix + "/…")] → /api/v1/…

await app.RunAsync();
