using System.Net;
using System.Net.Http.Json;
using Vitalink.Tests.Infrastructure;
using Xunit;

namespace Vitalink.Tests.Patients;

/// <summary>The docs/05 access matrix, endpoint by endpoint. Runs on SQL Server (dev machine).</summary>
[Collection("api")]
public class AccessControlTests : IAsyncLifetime
{
    private readonly VitalinkApiFactory _factory;
    private (int doctor1, int doctor2, int patient1, int patient2, int caregiver1) _ids;

    public AccessControlTests(VitalinkApiFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        SqlServerAvailability.Require();
        _factory.ResetDatabase();
        _ids = await TestSeed.SeedAsync(_factory.Services);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [SkippableFact]
    public async Task Doctor_cannot_read_another_doctors_patient_404_not_403()
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Doctor2Email); // doctor2 has NO patients
        var res = await client.AsBearer(token).GetAsync($"/api/patients/{_ids.patient1}");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [SkippableFact]
    public async Task Patient_cannot_read_another_patient()
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Patient2Email);
        var res = await client.AsBearer(token).GetAsync($"/api/patients/{_ids.patient1}");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [SkippableFact]
    public async Task Patient_cannot_use_the_patients_list_endpoint()
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Patient1Email);
        var res = await client.AsBearer(token).GetAsync("/api/patients");
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [SkippableFact]
    public async Task Caregiver_without_consent_gets_404_until_patient_consents()
    {
        var client = _factory.CreateClient();
        var doctorToken = await TestSeed.LoginAsync(client, TestSeed.Doctor1Email);

        // link caregiver (consent pending)
        var link = await client.AsBearer(doctorToken).PostAsJsonAsync($"/api/patients/{_ids.patient1}/caregivers",
            new { caregiverEmail = TestSeed.Caregiver1Email, relationship = "ابنه", canReceiveCriticalAlerts = true });
        Assert.Equal(HttpStatusCode.Created, link.StatusCode);
        var linkBody = await link.Content.ReadFromJsonAsync<LinkJson>();

        // caregiver has no access while consent is pending
        var caregiverClient = _factory.CreateClient();
        var caregiverToken = await TestSeed.LoginAsync(caregiverClient, TestSeed.Caregiver1Email);
        var denied = await caregiverClient.AsBearer(caregiverToken).GetAsync($"/api/patients/{_ids.patient1}");
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);

        // the PATIENT consents (not the caregiver)
        var patientClient = _factory.CreateClient();
        var patientToken = await TestSeed.LoginAsync(patientClient, TestSeed.Patient1Email);
        var consent = await patientClient.AsBearer(patientToken)
            .PostAsync($"/api/caregiver-links/{linkBody!.AssignmentId}/consent", null);
        Assert.Equal(HttpStatusCode.NoContent, consent.StatusCode);

        // now read works...
        var allowed = await caregiverClient.AsBearer(caregiverToken).GetAsync($"/api/patients/{_ids.patient1}");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);

        // ...but MedicalHistory stays hidden from caregivers (docs/05 privacy rule)
        var detail = await allowed.Content.ReadFromJsonAsync<DetailJson>();
        Assert.Null(detail!.MedicalHistory);

        // ...and caregiver writes stay forbidden
        var write = await caregiverClient.AsBearer(caregiverToken).PutAsJsonAsync($"/api/patients/{_ids.patient1}",
            new { fullName = "x", dateOfBirth = "1990-01-01", gender = "Male" });
        Assert.Equal(HttpStatusCode.NotFound, write.StatusCode); // below DoctorWrite -> 404
    }

    [SkippableFact]
    public async Task Doctor_creates_patient_with_profile_and_responsible_assignment_in_one_transaction()
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Doctor1Email);
        var res = await client.AsBearer(token).PostAsJsonAsync("/api/patients", new
        {
            fullName = "مريض جديد تجريبي",
            email = "t-patient3@vitalink.demo",
            dateOfBirth = "1975-06-20",
            gender = "Male",
            medicalHistory = "Synthetic history for tests"
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var created = await res.Content.ReadFromJsonAsync<CreatedJson>();
        Assert.False(string.IsNullOrEmpty(created!.TemporaryPassword));

        // the new patient can log in with the temporary password shown once to the doctor
        var patientClient = _factory.CreateClient();
        var login = await patientClient.PostAsJsonAsync("/api/auth/login",
            new { email = "t-patient3@vitalink.demo", password = created.TemporaryPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        // and the creating doctor sees them (assigned as responsible)
        var detail = await client.AsBearer(token).GetAsync($"/api/patients/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var body = await detail.Content.ReadFromJsonAsync<DetailJson>();
        Assert.Equal("Synthetic history for tests", body!.MedicalHistory); // doctor sees medical fields
        Assert.Contains(body.CareTeam, m => m.Kind == "Doctor" && m.IsResponsible && m.LinkStatus == "active");
    }

    [SkippableFact]
    public async Task Duplicate_email_is_rejected_with_error_code()
    {
        var client = _factory.CreateClient();
        var token = await TestSeed.LoginAsync(client, TestSeed.Doctor1Email);
        var res = await client.AsBearer(token).PostAsJsonAsync("/api/patients", new
        {
            fullName = "نسخة", email = TestSeed.Patient2Email, dateOfBirth = "1980-01-01", gender = "Female"
        });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Contains("EMAIL_ALREADY_USED", await res.Content.ReadAsStringAsync());
    }

    private record LinkJson(int AssignmentId);
    private record CreatedJson(int Id, string FullName, string Email, string TemporaryPassword);
    private record DetailJson(int Id, string? MedicalHistory, List<TeamJson> CareTeam);
    private record TeamJson(string Kind, bool IsResponsible, string LinkStatus);
}
