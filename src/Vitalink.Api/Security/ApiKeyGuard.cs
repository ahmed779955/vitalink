using System.Security.Cryptography;
using System.Text;
using Vitalink.Application.Common;

namespace Vitalink.Api.Security;

/// <summary>
/// Machine authentication for the non-user callers (simulator/device ingestion and the AI service).
/// A shared key travels in X-Api-Key and is compared in constant time. Fails CLOSED: if the key
/// is not configured the endpoint answers 503 instead of silently allowing everyone.
/// </summary>
public static class ApiKeyGuard
{
    public static void Require(HttpRequest request, IConfiguration config, string configPath)
    {
        var expected = config[configPath];
        if (string.IsNullOrWhiteSpace(expected))
            throw new ServiceException(503, "API_KEY_NOT_CONFIGURED",
                $"{configPath} is not set - this endpoint is disabled until it is (dotnet user-secrets)");

        var provided = request.Headers["X-Api-Key"].ToString();
        if (string.IsNullOrEmpty(provided))
            throw new ServiceException(401, "INVALID_API_KEY", "Missing X-Api-Key header");

        var a = Encoding.UTF8.GetBytes(provided);
        var b = Encoding.UTF8.GetBytes(expected);
        if (a.Length != b.Length || !CryptographicOperations.FixedTimeEquals(a, b))
            throw new ServiceException(401, "INVALID_API_KEY", "Invalid API key");
    }
}
