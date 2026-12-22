using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Tests.Infrastructure;

/// <summary>
/// API under test against VitalinkDb_Test. The test database is recreated per factory
/// (one per test collection). Test-only config values live here, never in git-tracked secrets.
/// </summary>
public class VitalinkApiFactory : WebApplicationFactory<Program>
{
    public const string JwtKey = "tests-only-jwt-key-0123456789abcdef";
    public const string IngestionKey = "tests-only-ingestion-key";
    public const string AiKey = "tests-only-ai-key";
    public const string DemoPassword = "Demo1234";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:VitalinkDb"] = SqlServerAvailability.TestConnectionString,
                ["Jwt:Key"] = JwtKey,
                ["Jwt:Issuer"] = "vitalink-test",
                ["Jwt:Audience"] = "vitalink-test",
                ["Ingestion:ApiKey"] = IngestionKey,
                ["Ai:ApiKey"] = AiKey,
                ["Seed:DemoPassword"] = DemoPassword
            });
        });
    }

    public void ResetDatabase()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VitalinkDbContext>();
        db.Database.EnsureDeleted();
        db.Database.Migrate();
    }
}

[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<VitalinkApiFactory> { }
