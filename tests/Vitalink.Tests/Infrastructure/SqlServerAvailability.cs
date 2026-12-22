using Microsoft.Data.SqlClient;

namespace Vitalink.Tests.Infrastructure;

/// <summary>
/// Integration tests run against VitalinkDb_Test on localhost\SQL2022 (docs/02: SQL Server
/// features must be tested on SQL Server). On a machine without it (CI sandbox) every such
/// test SKIPS loudly instead of failing or being silently dropped.
/// </summary>
public static class SqlServerAvailability
{
    public const string TestConnectionString =
        "Server=localhost\\SQL2022;Database=VitalinkDb_Test;Trusted_Connection=True;TrustServerCertificate=True;";

    private static readonly Lazy<bool> _available = new(Check);
    public static bool IsAvailable => _available.Value;

    private static bool Check()
    {
        try
        {
            var builder = new SqlConnectionStringBuilder(TestConnectionString) { ConnectTimeout = 2 };
            using var conn = new SqlConnection(builder.ConnectionString);
            conn.Open();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void Require() => Skip.IfNot(IsAvailable,
        "SQL Server localhost\\SQL2022 not reachable - integration test runs on the dev machine");
}
