using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Vitalink.Infrastructure.Persistence;

/// <summary>
/// Design-time factory so `dotnet ef` can build the context without running the API.
/// The connection string here is only used by the EF tools on the dev machine; it matches
/// the approved dev instance (localhost, Windows auth). Override with the
/// VITALINK_CS environment variable if needed.
/// </summary>
public class VitalinkDbContextFactory : IDesignTimeDbContextFactory<VitalinkDbContext>
{
    public VitalinkDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("VITALINK_CS")
            ?? "Server=localhost;Database=VitalinkDb;Trusted_Connection=True;TrustServerCertificate=True;";
        var options = new DbContextOptionsBuilder<VitalinkDbContext>().UseSqlServer(cs).Options;
        return new VitalinkDbContext(options);
    }
}
