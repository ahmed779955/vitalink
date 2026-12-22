using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Vitalink.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MeasurementTypes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Unit = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MinPlausibleValue = table.Column<decimal>(type: "decimal(10,3)", nullable: true),
                    MaxPlausibleValue = table.Column<decimal>(type: "decimal(10,3)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeasurementTypes", x => x.Id);
                    table.CheckConstraint("CK_MeasurementTypes_Range", "[MinPlausibleValue] IS NULL OR [MaxPlausibleValue] IS NULL OR [MinPlausibleValue] <= [MaxPlausibleValue]");
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FullName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Role = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedUserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    EmailConfirmed = table.Column<bool>(type: "bit", nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SecurityStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PhoneNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    PhoneNumberConfirmed = table.Column<bool>(type: "bit", nullable: false),
                    TwoFactorEnabled = table.Column<bool>(type: "bit", nullable: false),
                    LockoutEnd = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LockoutEnabled = table.Column<bool>(type: "bit", nullable: false),
                    AccessFailedCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                    table.UniqueConstraint("AK_Users_Id_Role", x => new { x.Id, x.Role });
                    table.CheckConstraint("CK_Users_Role", "[Role] IN ('Doctor','Patient','Caregiver')");
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetUserClaims_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserLogins",
                columns: table => new
                {
                    LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ProviderKey = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ProviderDisplayName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UserId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserLogins", x => new { x.LoginProvider, x.ProviderKey });
                    table.ForeignKey(
                        name: "FK_AspNetUserLogins_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserTokens",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "int", nullable: false),
                    LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Value = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                    table.ForeignKey(
                        name: "FK_AspNetUserTokens_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CaregiverProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    Role = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "Caregiver"),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CaregiverProfiles", x => x.Id);
                    table.CheckConstraint("CK_CaregiverProfiles_Role", "[Role] = 'Caregiver'");
                    table.ForeignKey(
                        name: "FK_CaregiverProfiles_Users_Id_Role",
                        columns: x => new { x.Id, x.Role },
                        principalTable: "Users",
                        principalColumns: new[] { "Id", "Role" });
                });

            migrationBuilder.CreateTable(
                name: "DoctorProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    Role = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "Doctor"),
                    Specialty = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DoctorProfiles", x => x.Id);
                    table.CheckConstraint("CK_DoctorProfiles_Role", "[Role] = 'Doctor'");
                    table.ForeignKey(
                        name: "FK_DoctorProfiles_Users_Id_Role",
                        columns: x => new { x.Id, x.Role },
                        principalTable: "Users",
                        principalColumns: new[] { "Id", "Role" });
                });

            migrationBuilder.CreateTable(
                name: "PatientProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    Role = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "Patient"),
                    DateOfBirth = table.Column<DateOnly>(type: "date", nullable: false),
                    Gender = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    MedicalHistory = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    BaselineConditions = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PatientProfiles", x => x.Id);
                    table.CheckConstraint("CK_PatientProfiles_Role", "[Role] = 'Patient'");
                    table.ForeignKey(
                        name: "FK_PatientProfiles_Users_Id_Role",
                        columns: x => new { x.Id, x.Role },
                        principalTable: "Users",
                        principalColumns: new[] { "Id", "Role" });
                });

            migrationBuilder.CreateTable(
                name: "CaregiverPatientAssignments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CaregiverId = table.Column<int>(type: "int", nullable: false),
                    PatientId = table.Column<int>(type: "int", nullable: false),
                    Relationship = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    CanReceiveCriticalAlerts = table.Column<bool>(type: "bit", nullable: false),
                    AssignedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConsentAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EndedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CaregiverPatientAssignments", x => x.Id);
                    table.CheckConstraint("CK_CPA_EndedAfterConsent", "[EndedAt] IS NULL OR [EndedAt] >= [ConsentAt]");
                    table.ForeignKey(
                        name: "FK_CaregiverPatientAssignments_CaregiverProfiles_CaregiverId",
                        column: x => x.CaregiverId,
                        principalTable: "CaregiverProfiles",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CaregiverPatientAssignments_PatientProfiles_PatientId",
                        column: x => x.PatientId,
                        principalTable: "PatientProfiles",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Devices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SerialNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    DeviceType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Model = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    PatientId = table.Column<int>(type: "int", nullable: true),
                    ConnectionStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    LastSeenAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices", x => x.Id);
                    table.CheckConstraint("CK_Devices_ConnectionStatus", "[ConnectionStatus] IN ('Unknown','Online','Offline')");
                    table.CheckConstraint("CK_Devices_DeviceType", "[DeviceType] IN ('Wearable','BloodPressureMonitor','GlucoseMeter','Simulator')");
                    table.ForeignKey(
                        name: "FK_Devices_PatientProfiles_PatientId",
                        column: x => x.PatientId,
                        principalTable: "PatientProfiles",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "DoctorPatientAssignments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DoctorId = table.Column<int>(type: "int", nullable: false),
                    PatientId = table.Column<int>(type: "int", nullable: false),
                    IsResponsible = table.Column<bool>(type: "bit", nullable: false),
                    AssignedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DoctorPatientAssignments", x => x.Id);
                    table.CheckConstraint("CK_DPA_EndedAfterAssigned", "[EndedAt] IS NULL OR [EndedAt] >= [AssignedAt]");
                    table.ForeignKey(
                        name: "FK_DoctorPatientAssignments_DoctorProfiles_DoctorId",
                        column: x => x.DoctorId,
                        principalTable: "DoctorProfiles",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_DoctorPatientAssignments_PatientProfiles_PatientId",
                        column: x => x.PatientId,
                        principalTable: "PatientProfiles",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EmergencyContacts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PatientId = table.Column<int>(type: "int", nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Relationship = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    PhoneNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmergencyContacts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmergencyContacts_PatientProfiles_PatientId",
                        column: x => x.PatientId,
                        principalTable: "PatientProfiles",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Measurements",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeviceId = table.Column<int>(type: "int", nullable: true),
                    PatientId = table.Column<int>(type: "int", nullable: false),
                    Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: true),
                    MeasuredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PayloadHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Measurements", x => x.Id);
                    table.CheckConstraint("CK_Measurements_Source", "[Source] IN ('Device','Simulator','Manual')");
                    table.ForeignKey(
                        name: "FK_Measurements_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Measurements_PatientProfiles_PatientId",
                        column: x => x.PatientId,
                        principalTable: "PatientProfiles",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "MeasurementValues",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MeasurementId = table.Column<long>(type: "bigint", nullable: false),
                    MeasurementTypeId = table.Column<int>(type: "int", nullable: false),
                    Value = table.Column<decimal>(type: "decimal(10,3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeasurementValues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MeasurementValues_MeasurementTypes_MeasurementTypeId",
                        column: x => x.MeasurementTypeId,
                        principalTable: "MeasurementTypes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MeasurementValues_Measurements_MeasurementId",
                        column: x => x.MeasurementId,
                        principalTable: "Measurements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RiskAssessments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MeasurementId = table.Column<long>(type: "bigint", nullable: false),
                    PatientId = table.Column<int>(type: "int", nullable: false),
                    Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ModelVersion = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    RiskLevel = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    FindingsJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValue: "[]"),
                    RiskScore = table.Column<decimal>(type: "decimal(6,4)", nullable: true),
                    ConfidenceScore = table.Column<decimal>(type: "decimal(6,4)", nullable: true),
                    Explanation = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    QualityFlag = table.Column<bool>(type: "bit", nullable: false),
                    IsReanalysis = table.Column<bool>(type: "bit", nullable: false),
                    AssessedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RiskAssessments", x => x.Id);
                    table.CheckConstraint("CK_RiskAssessments_RiskLevel", "[RiskLevel] IN ('Normal','Warning','Critical')");
                    table.CheckConstraint("CK_RiskAssessments_Source", "[Source] IN ('RuleBased','AiModel')");
                    table.ForeignKey(
                        name: "FK_RiskAssessments_Measurements_MeasurementId",
                        column: x => x.MeasurementId,
                        principalTable: "Measurements",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RiskAssessments_PatientProfiles_PatientId",
                        column: x => x.PatientId,
                        principalTable: "PatientProfiles",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Alerts",
                columns: table => new
                {
                    AlertId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PatientId = table.Column<int>(type: "int", nullable: false),
                    AlertType = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Severity = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    TriggerKind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    OccurrenceCount = table.Column<int>(type: "int", nullable: false),
                    OpenedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastSeenAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolvedByUserId = table.Column<int>(type: "int", nullable: true),
                    TriggerAssessmentId = table.Column<long>(type: "bigint", nullable: true),
                    LastAssessmentId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alerts", x => x.AlertId);
                    table.CheckConstraint("CK_Alerts_OccurrenceCount", "[OccurrenceCount] >= 1");
                    table.CheckConstraint("CK_Alerts_ResolvedAfterOpened", "[ResolvedAt] IS NULL OR [ResolvedAt] >= [OpenedAt]");
                    table.CheckConstraint("CK_Alerts_Severity", "[Severity] IN ('Warning','Critical')");
                    table.CheckConstraint("CK_Alerts_Status", "[Status] IN ('Active','Acknowledged','Resolved','Cancelled','AutoClosed')");
                    table.ForeignKey(
                        name: "FK_Alerts_PatientProfiles_PatientId",
                        column: x => x.PatientId,
                        principalTable: "PatientProfiles",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Alerts_RiskAssessments_LastAssessmentId",
                        column: x => x.LastAssessmentId,
                        principalTable: "RiskAssessments",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Alerts_RiskAssessments_TriggerAssessmentId",
                        column: x => x.TriggerAssessmentId,
                        principalTable: "RiskAssessments",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "AlertRecipients",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AlertId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    NotifiedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReadAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AcknowledgedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlertRecipients", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AlertRecipients_Alerts_AlertId",
                        column: x => x.AlertId,
                        principalTable: "Alerts",
                        principalColumn: "AlertId");
                    table.ForeignKey(
                        name: "FK_AlertRecipients_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "HardwareCommands",
                columns: table => new
                {
                    CommandId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AlertId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PatientId = table.Column<int>(type: "int", nullable: false),
                    DeviceId = table.Column<int>(type: "int", nullable: false),
                    CommandType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CommandPayload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    StatusDetail = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HardwareCommands", x => x.CommandId);
                    table.CheckConstraint("CK_HardwareCommands_Attempts", "[AttemptCount] >= 0");
                    table.CheckConstraint("CK_HardwareCommands_CommandType", "[CommandType] IN ('ActivateAlert','CancelAlert')");
                    table.CheckConstraint("CK_HardwareCommands_Expiry", "[ExpiresAt] > [CreatedAt]");
                    table.CheckConstraint("CK_HardwareCommands_PayloadJson", "ISJSON([CommandPayload]) = 1");
                    table.CheckConstraint("CK_HardwareCommands_Status", "[Status] IN ('Pending','Published','DeviceReceived','DeviceExecuted','Rejected','Failed','Expired','DeviceOffline')");
                    table.ForeignKey(
                        name: "FK_HardwareCommands_Alerts_AlertId",
                        column: x => x.AlertId,
                        principalTable: "Alerts",
                        principalColumn: "AlertId");
                    table.ForeignKey(
                        name: "FK_HardwareCommands_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_HardwareCommands_PatientProfiles_PatientId",
                        column: x => x.PatientId,
                        principalTable: "PatientProfiles",
                        principalColumn: "Id");
                });

            migrationBuilder.InsertData(
                table: "MeasurementTypes",
                columns: new[] { "Id", "Code", "DisplayName", "MaxPlausibleValue", "MinPlausibleValue", "Unit" },
                values: new object[,]
                {
                    { 1, "HeartRate", "Heart rate", 300m, 0m, "bpm" },
                    { 2, "SpO2", "Blood oxygen saturation", 100m, 0m, "%" },
                    { 3, "Temperature", "Body temperature", 45m, 20m, "C" },
                    { 4, "SystolicBloodPressure", "Systolic blood pressure", 350m, 0m, "mmHg" },
                    { 5, "DiastolicBloodPressure", "Diastolic blood pressure", 250m, 0m, "mmHg" },
                    { 6, "PulseRate", "Pulse rate (from BP device)", 300m, 0m, "bpm" },
                    { 7, "BloodGlucose", "Blood glucose", 1000m, 0m, "mg/dL" },
                    { 8, "RespiratoryRate", "Respiratory rate", 100m, 0m, "breaths/min" },
                    { 9, "MeanArterialPressure", "Mean arterial pressure", 300m, 0m, "mmHg" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_AlertRecipients_AlertId_UserId",
                table: "AlertRecipients",
                columns: new[] { "AlertId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AlertRecipients_UserId_AlertId",
                table: "AlertRecipients",
                columns: new[] { "UserId", "AlertId" });

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_AlertId_PatientId",
                table: "Alerts",
                columns: new[] { "AlertId", "PatientId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_LastAssessmentId",
                table: "Alerts",
                column: "LastAssessmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_PatientId_AlertType",
                table: "Alerts",
                columns: new[] { "PatientId", "AlertType" },
                unique: true,
                filter: "[Status] IN ('Active','Acknowledged')");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_PatientId_Status_OpenedAt",
                table: "Alerts",
                columns: new[] { "PatientId", "Status", "OpenedAt" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_TriggerAssessmentId",
                table: "Alerts",
                column: "TriggerAssessmentId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserClaims_UserId",
                table: "AspNetUserClaims",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserLogins_UserId",
                table: "AspNetUserLogins",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_CaregiverPatientAssignments_CaregiverId_PatientId",
                table: "CaregiverPatientAssignments",
                columns: new[] { "CaregiverId", "PatientId" },
                unique: true,
                filter: "[EndedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CaregiverPatientAssignments_PatientId",
                table: "CaregiverPatientAssignments",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_CaregiverProfiles_Id_Role",
                table: "CaregiverProfiles",
                columns: new[] { "Id", "Role" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Devices_Id_PatientId",
                table: "Devices",
                columns: new[] { "Id", "PatientId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Devices_PatientId",
                table: "Devices",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_SerialNumber",
                table: "Devices",
                column: "SerialNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DoctorPatientAssignments_DoctorId_PatientId",
                table: "DoctorPatientAssignments",
                columns: new[] { "DoctorId", "PatientId" },
                unique: true,
                filter: "[EndedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DoctorPatientAssignments_PatientId",
                table: "DoctorPatientAssignments",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_DoctorProfiles_Id_Role",
                table: "DoctorProfiles",
                columns: new[] { "Id", "Role" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyContacts_PatientId",
                table: "EmergencyContacts",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_HardwareCommands_AlertId_DeviceId_CommandType",
                table: "HardwareCommands",
                columns: new[] { "AlertId", "DeviceId", "CommandType" },
                unique: true,
                filter: "[Status] IN ('Pending','Published','DeviceReceived') AND [AlertId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_HardwareCommands_DeviceId",
                table: "HardwareCommands",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_HardwareCommands_PatientId",
                table: "HardwareCommands",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_Measurements_DeviceId_MeasuredAt",
                table: "Measurements",
                columns: new[] { "DeviceId", "MeasuredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Measurements_EventId",
                table: "Measurements",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Measurements_Id_PatientId",
                table: "Measurements",
                columns: new[] { "Id", "PatientId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Measurements_PatientId_MeasuredAt",
                table: "Measurements",
                columns: new[] { "PatientId", "MeasuredAt" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_MeasurementTypes_Code",
                table: "MeasurementTypes",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeasurementValues_MeasurementId_MeasurementTypeId",
                table: "MeasurementValues",
                columns: new[] { "MeasurementId", "MeasurementTypeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeasurementValues_MeasurementTypeId",
                table: "MeasurementValues",
                column: "MeasurementTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_PatientProfiles_Id_Role",
                table: "PatientProfiles",
                columns: new[] { "Id", "Role" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RiskAssessments_Id_PatientId",
                table: "RiskAssessments",
                columns: new[] { "Id", "PatientId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RiskAssessments_MeasurementId_Source_ModelVersion",
                table: "RiskAssessments",
                columns: new[] { "MeasurementId", "Source", "ModelVersion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RiskAssessments_PatientId",
                table: "RiskAssessments",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "EmailIndex",
                table: "Users",
                column: "NormalizedEmail",
                unique: true,
                filter: "[NormalizedEmail] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UserNameIndex",
                table: "Users",
                column: "NormalizedUserName",
                unique: true,
                filter: "[NormalizedUserName] IS NOT NULL");
            // ERD v2 section 3: composite FKs that prove a child row belongs to the SAME patient
            // as its parent (SQL Server skips the check when any member is NULL - intended).
            migrationBuilder.Sql("""
                ALTER TABLE [Measurements] ADD CONSTRAINT [FK_Measurements_Devices_DeviceId_PatientId]
                    FOREIGN KEY ([DeviceId], [PatientId]) REFERENCES [Devices] ([Id], [PatientId]);
                ALTER TABLE [RiskAssessments] ADD CONSTRAINT [FK_RiskAssessments_Measurements_MeasurementId_PatientId]
                    FOREIGN KEY ([MeasurementId], [PatientId]) REFERENCES [Measurements] ([Id], [PatientId]);
                ALTER TABLE [Alerts] ADD CONSTRAINT [FK_Alerts_RiskAssessments_TriggerAssessmentId_PatientId]
                    FOREIGN KEY ([TriggerAssessmentId], [PatientId]) REFERENCES [RiskAssessments] ([Id], [PatientId]);
                ALTER TABLE [Alerts] ADD CONSTRAINT [FK_Alerts_RiskAssessments_LastAssessmentId_PatientId]
                    FOREIGN KEY ([LastAssessmentId], [PatientId]) REFERENCES [RiskAssessments] ([Id], [PatientId]);
                ALTER TABLE [HardwareCommands] ADD CONSTRAINT [FK_HardwareCommands_Devices_DeviceId_PatientId]
                    FOREIGN KEY ([DeviceId], [PatientId]) REFERENCES [Devices] ([Id], [PatientId]);
                ALTER TABLE [HardwareCommands] ADD CONSTRAINT [FK_HardwareCommands_Alerts_AlertId_PatientId]
                    FOREIGN KEY ([AlertId], [PatientId]) REFERENCES [Alerts] ([AlertId], [PatientId]);
                """);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE [HardwareCommands] DROP CONSTRAINT [FK_HardwareCommands_Alerts_AlertId_PatientId];
                ALTER TABLE [HardwareCommands] DROP CONSTRAINT [FK_HardwareCommands_Devices_DeviceId_PatientId];
                ALTER TABLE [Alerts] DROP CONSTRAINT [FK_Alerts_RiskAssessments_LastAssessmentId_PatientId];
                ALTER TABLE [Alerts] DROP CONSTRAINT [FK_Alerts_RiskAssessments_TriggerAssessmentId_PatientId];
                ALTER TABLE [RiskAssessments] DROP CONSTRAINT [FK_RiskAssessments_Measurements_MeasurementId_PatientId];
                ALTER TABLE [Measurements] DROP CONSTRAINT [FK_Measurements_Devices_DeviceId_PatientId];
                """);
            migrationBuilder.DropTable(
                name: "AlertRecipients");

            migrationBuilder.DropTable(
                name: "AspNetUserClaims");

            migrationBuilder.DropTable(
                name: "AspNetUserLogins");

            migrationBuilder.DropTable(
                name: "AspNetUserTokens");

            migrationBuilder.DropTable(
                name: "CaregiverPatientAssignments");

            migrationBuilder.DropTable(
                name: "DoctorPatientAssignments");

            migrationBuilder.DropTable(
                name: "EmergencyContacts");

            migrationBuilder.DropTable(
                name: "HardwareCommands");

            migrationBuilder.DropTable(
                name: "MeasurementValues");

            migrationBuilder.DropTable(
                name: "CaregiverProfiles");

            migrationBuilder.DropTable(
                name: "DoctorProfiles");

            migrationBuilder.DropTable(
                name: "Alerts");

            migrationBuilder.DropTable(
                name: "MeasurementTypes");

            migrationBuilder.DropTable(
                name: "RiskAssessments");

            migrationBuilder.DropTable(
                name: "Measurements");

            migrationBuilder.DropTable(
                name: "Devices");

            migrationBuilder.DropTable(
                name: "PatientProfiles");

            migrationBuilder.DropTable(
                name: "Users");
        }
    }
}
