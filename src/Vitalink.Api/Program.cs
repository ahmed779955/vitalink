using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using Vitalink.Api.Middleware;
using Vitalink.Api.OpenApi;
using Vitalink.Api.Services;
using Vitalink.Application.Common;
using Vitalink.Infrastructure;
using Vitalink.Infrastructure.Auth;
using Vitalink.Infrastructure.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddVitalinkInfrastructure(builder.Configuration);
builder.Services.AddVitalinkIdentity();

// JWT bearer: validates issuer, audience, lifetime and signature (security checklist).
var jwt = builder.Configuration.GetSection(JwtOptions.SectionName);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt["Issuer"],
            ValidateAudience = true,
            ValidAudience = jwt["Audience"],
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["Key"] ?? throw new InvalidOperationException("Jwt:Key missing - set it with dotnet user-secrets")))
        };
        // Consistent error shape for auth failures too (401 INVALID_CREDENTIALS / 403 ACCESS_DENIED).
        o.Events = new JwtBearerEvents
        {
            OnChallenge = async ctx =>
            {
                ctx.HandleResponse();
                await WriteAuthError(ctx.HttpContext, 401, "INVALID_CREDENTIALS", "Authentication required");
            },
            OnForbidden = async ctx => await WriteAuthError(ctx.HttpContext, 403, "ACCESS_DENIED", "You do not have access to this resource")
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<ProblemDetailsMiddleware>();

builder.Services.AddOpenApi(o => o.AddDocumentTransformer<BearerSecurityTransformer>());

var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod()));

// Rate limiting: strict on auth, generous fixed window on machine endpoints.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("auth", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("machine", http => RateLimitPartition.GetFixedWindowLimiter(
        "machine", _ => new FixedWindowRateLimiterOptions { PermitLimit = 600, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

// `dotnet run --project src/Vitalink.Api -- seed` builds the full synthetic demo dataset
// (8 patients, devices, ~24h of history through the real ingestion pipeline) and exits.
if (args.Any(a => string.Equals(a, "seed", StringComparison.OrdinalIgnoreCase)))
{
    using var seedScope = app.Services.CreateScope();
    var summary = await Vitalink.Infrastructure.Services.SeedDemoData.SeedAsync(app.Services);
    Console.WriteLine($"Seeded: patients={summary.Patients} devices={summary.Devices} " +
                      $"measurements={summary.Measurements} values={summary.Values} alerts={summary.Alerts} " +
                      $"in {summary.Elapsed.TotalSeconds:0.0}s");
    return;
}

if (app.Environment.IsDevelopment())
{
    try
    {
        await SeedService.SeedBaseAccountsAsync(app.Services);
    }
    catch (Exception ex)
    {
        // Seeding must never block startup (e.g. SQL Server not up yet). Logged without data.
        app.Logger.LogWarning("Seeding skipped: {Reason}", ex.GetType().Name);
    }
    app.MapOpenApi();
    app.UseSwaggerUI(ui => ui.SwaggerEndpoint("/openapi/v1.json", "VITALINK API v1"));
}

app.UseMiddleware<ProblemDetailsMiddleware>();

// Security headers (security checklist). CSP tightened for the API's own responses only.
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});

app.UseHttpsRedirection();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapGet("/api/health/ready", async (Vitalink.Infrastructure.Persistence.VitalinkDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct)
        ? Results.Ok(new { status = "ready" })
        : Results.Problem(statusCode: 503, title: "Database not reachable"));

app.Run();

static async Task WriteAuthError(HttpContext context, int status, string code, string title)
{
    context.Response.StatusCode = status;
    context.Response.ContentType = "application/problem+json";
    await context.Response.WriteAsync(JsonSerializer.Serialize(new ProblemDetails
    {
        Type = "about:blank",
        Title = title,
        Status = status,
        Extensions = { ["errorCode"] = code, ["traceId"] = context.TraceIdentifier }
    }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
}

public partial class Program { } // for WebApplicationFactory in tests
