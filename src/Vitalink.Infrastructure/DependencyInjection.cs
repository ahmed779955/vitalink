using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Vitalink.Application.Interfaces;
using Vitalink.Domain.Entities;
using Vitalink.Infrastructure.Auth;
using Vitalink.Infrastructure.Persistence;
using Vitalink.Infrastructure.Services;

namespace Vitalink.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddVitalinkInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<VitalinkDbContext>(opt =>
            opt.UseSqlServer(config.GetConnectionString("VitalinkDb")));

        services.Configure<JwtOptions>(config.GetSection(JwtOptions.SectionName));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<JwtTokenService>();
        services.AddScoped<IPatientAccessService, PatientAccessService>();
        services.AddScoped<PatientService>();
        services.AddScoped<CareTeamService>();
        services.AddScoped<DeviceService>();

        // Risk + alert engine (docs/04, docs/09). Options come from appsettings sections.
        services.Configure<Vitalink.Application.Risk.RiskRulesOptions>(
            config.GetSection(Vitalink.Application.Risk.RiskRulesOptions.SectionName));
        services.Configure<Vitalink.Application.Alerts.AlertPolicyOptions>(
            config.GetSection(Vitalink.Application.Alerts.AlertPolicyOptions.SectionName));
        services.AddScoped<Vitalink.Application.Measurements.MeasurementValidator>();
        services.AddScoped<Vitalink.Application.Risk.IRiskAssessor, Vitalink.Application.Risk.RuleBasedRiskAssessor>();
        services.AddScoped<Vitalink.Application.Alerts.IAlertStore, AlertStore>();
        services.AddScoped<Vitalink.Application.Alerts.AlertService>();
        services.AddScoped<IngestionService>();
        services.AddScoped<AlertQueryService>();
        services.AddScoped<HardwareCommandService>();
        services.AddScoped<AiAssessmentService>();
        services.AddScoped<DashboardService>();

        // Background services (docs/07). All are idempotent sweeps; the monitor can be disabled in config.
        services.AddHostedService<Vitalink.Infrastructure.BackgroundServices.DeviceConnectivityService>();
        services.AddHostedService<Vitalink.Infrastructure.BackgroundServices.HardwareCommandExpiryService>();
        services.AddHostedService<Vitalink.Infrastructure.BackgroundServices.AiSilenceFallbackService>();
        return services;
    }

    public static IdentityBuilder AddVitalinkIdentity(this IServiceCollection services)
    {
        return services.AddIdentityCore<ApplicationUser>(o =>
            {
                // Strong-ish but demo-manageable policy (docs: strong password policy).
                o.Password.RequiredLength = 8;
                o.Password.RequireDigit = true;
                o.Password.RequireUppercase = true;
                o.Password.RequireLowercase = true;
                o.Password.RequireNonAlphanumeric = false;
                // Lockout after repeated failures (security checklist).
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.AllowedForNewUsers = true;
                o.User.RequireUniqueEmail = true;
            })
            .AddEntityFrameworkStores<VitalinkDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();
    }
}
