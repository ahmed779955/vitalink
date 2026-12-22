using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Vitalink.Tests.Infrastructure;
using Xunit;

namespace Vitalink.Tests.Devices;

/// <summary>
/// Hardware command lifecycle without a broker (docs/04): Pending -> DeviceReceived -> DeviceExecuted,
/// only from a device ack, with valid transitions only and idempotent repeats.
/// </summary>
[Collection("api")]
public class HardwareCommandTests : IAsyncLifetime
{
    private readonly VitalinkApiFactory _factory;
    private (int doctor1, int doctor2, int patient1, int patient2, int caregiver1) _ids;
    private Guid _commandId;

    public HardwareCommandTests(VitalinkApiFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        SqlServerAvailability.Require();
        _factory.ResetDatabase();
        _ids = await TestSeed.SeedAsync(_factory.Services);
        await TestSeed.EnsureDeviceAsync(_factory.Services, AlertScenario.DeviceSerial, _ids.patient1);

        var machine = _factory.MachineClient(VitalinkApiFactory.AiKey);
        var alertId = await AlertScenario.OpenCriticalAlertAsync(machine, AlertScenario.DeviceSerial);

        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Doctor1Email);
        var detail = await client.AsBearer(token).GetFromJsonAsync<DetailJson>($"/api/alerts/{alertId}");
        _commandId = detail!.HardwareCommands.Single().CommandId;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [SkippableFact]
    public async Task The_command_walks_received_then_executed()
    {
        var device = _factory.MachineClient(VitalinkApiFactory.IngestionKey);

        var received = await device.PostAsJsonAsync($"/api/devices/commands/{_commandId}/ack", new { status = "Received" });
        Assert.Equal(HttpStatusCode.NoContent, received.StatusCode);

        var executed = await device.PostAsJsonAsync($"/api/devices/commands/{_commandId}/ack", new { status = "Executed", detail = "led+vibration 30s" });
        Assert.Equal(HttpStatusCode.NoContent, executed.StatusCode);

        var status = await CommandStatusAsync();
        Assert.Equal("DeviceExecuted", status);
    }

    [SkippableFact]
    public async Task A_repeated_ack_is_idempotent()
    {
        var device = _factory.MachineClient(VitalinkApiFactory.IngestionKey);
        await device.PostAsJsonAsync($"/api/devices/commands/{_commandId}/ack", new { status = "Received" });
        var again = await device.PostAsJsonAsync($"/api/devices/commands/{_commandId}/ack", new { status = "Received" });
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
    }

    [SkippableFact]
    public async Task Executing_without_receiving_first_is_an_invalid_transition()
    {
        var device = _factory.MachineClient(VitalinkApiFactory.IngestionKey);
        var res = await device.PostAsJsonAsync($"/api/devices/commands/{_commandId}/ack", new { status = "Executed" });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Contains("INVALID_STATE_TRANSITION", await res.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task A_command_can_be_rejected_with_a_detail()
    {
        var device = _factory.MachineClient(VitalinkApiFactory.IngestionKey);
        var res = await device.PostAsJsonAsync($"/api/devices/commands/{_commandId}/ack",
            new { status = "Rejected", detail = "no actuator" });
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        Assert.Equal("Rejected", await CommandStatusAsync());
    }

    [SkippableFact]
    public async Task An_ack_needs_the_machine_key()
    {
        var res = await _factory.CreateClient()
            .PostAsJsonAsync($"/api/devices/commands/{_commandId}/ack", new { status = "Received" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [SkippableFact]
    public async Task An_unknown_command_is_404()
    {
        var device = _factory.MachineClient(VitalinkApiFactory.IngestionKey);
        var res = await device.PostAsJsonAsync($"/api/devices/commands/{Guid.NewGuid()}/ack", new { status = "Received" });
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    private async Task<string?> CommandStatusAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Vitalink.Infrastructure.Persistence.VitalinkDbContext>();
        var command = await db.HardwareCommands.AsNoTracking().SingleAsync(c => c.CommandId == _commandId);
        return command.Status.ToString();
    }

    private record CommandDetail(Guid CommandId, string CommandType, string Status);
    private record DetailJson(Guid AlertId, List<CommandDetail> HardwareCommands);
}
