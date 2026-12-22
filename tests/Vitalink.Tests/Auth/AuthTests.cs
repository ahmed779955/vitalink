using System.Net;
using System.Net.Http.Json;
using Vitalink.Tests.Infrastructure;
using Xunit;

namespace Vitalink.Tests.Auth;

[Collection("api")]
public class AuthTests : IAsyncLifetime
{
    private readonly VitalinkApiFactory _factory;

    public AuthTests(VitalinkApiFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        SqlServerAvailability.Require();
        _factory.ResetDatabase();
        await TestSeed.SeedAsync(_factory.Services);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [SkippableFact]
    public async Task Login_succeeds_and_role_claim_matches_users_role()
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Doctor1Email);
        Assert.False(string.IsNullOrEmpty(token));
        var me = await client.AsBearer(token).GetFromJsonAsync<MeJson>("/api/auth/me");
        Assert.Equal("Doctor", me!.Role);
    }

    [SkippableFact]
    public async Task Login_fails_with_same_message_for_unknown_email_and_wrong_password()
    {
        var client = _factory.CreateClient();
        var unknown = await client.PostAsJsonAsync("/api/auth/login", new { email = "nobody@vitalink.demo", password = "Whatever1" });
        var wrong = await client.PostAsJsonAsync("/api/auth/login", new { email = TestSeed.Doctor1Email, password = "WrongPass1" });
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Contains("INVALID_CREDENTIALS", await unknown.Content.ReadAsStringAsync());
        Assert.Contains("INVALID_CREDENTIALS", await wrong.Content.ReadAsStringAsync());
        // identical titles: no account enumeration
        Assert.Equal(await unknown.Content.ReadAsStringAsync(), await wrong.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task Missing_token_returns_401()
    {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [SkippableFact]
    public async Task Change_password_rejects_wrong_current_password()
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Patient2Email);
        var res = await client.AsBearer(token).PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = "WrongPass1", newPassword = "NewPass123" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    private record MeJson(int Id, string FullName, string Email, string Role, int? PatientId);
}
