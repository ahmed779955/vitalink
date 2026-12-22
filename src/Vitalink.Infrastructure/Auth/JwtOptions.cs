namespace Vitalink.Infrastructure.Auth;

public class JwtOptions
{
    public const string SectionName = "Jwt";
    public string Issuer { get; set; } = "vitalink";
    public string Audience { get; set; } = "vitalink-web";
    public int ExpiryMinutes { get; set; } = 60;
    public string Key { get; set; } = ""; // from user-secrets, NEVER committed
}
