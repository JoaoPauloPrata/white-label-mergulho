using AzuliaWhiteLabel.Application.AccessTokens;
using AzuliaWhiteLabel.Infrastructure.Persistence.AccessTokens;
using AzuliaWhiteLabel.Application.Academics;
using AzuliaWhiteLabel.Application.Access;
using AzuliaWhiteLabel.Application.Attendance;
using AzuliaWhiteLabel.Application.Evaluations;
using AzuliaWhiteLabel.Application.Notifications;
using AzuliaWhiteLabel.Application.Platform;
using AzuliaWhiteLabel.Infrastructure.Hosting;
using AzuliaWhiteLabel.Infrastructure.Persistence.Platform;
using AzuliaWhiteLabel.Infrastructure.Persistence.Notifications;
using AzuliaWhiteLabel.Infrastructure.Persistence.Evaluations;
using AzuliaWhiteLabel.Infrastructure.Persistence.Attendance;
using AzuliaWhiteLabel.Application.Classes;
using AzuliaWhiteLabel.Application.Students;
using AzuliaWhiteLabel.Infrastructure.Jobs;
using AzuliaWhiteLabel.Infrastructure.Persistence.Academics;
using AzuliaWhiteLabel.Infrastructure.Persistence.Classes;
using AzuliaWhiteLabel.Infrastructure.Persistence.Students;
using AzuliaWhiteLabel.Application.Branding;
using AzuliaWhiteLabel.Application.Invitations;
using AzuliaWhiteLabel.Infrastructure.Identity;
using AzuliaWhiteLabel.Infrastructure.Persistence.Invitations;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Diagnostics;
using AzuliaWhiteLabel.Application.Members;
using AzuliaWhiteLabel.Application.Profiles;
using AzuliaWhiteLabel.Application.Schools;
using AzuliaWhiteLabel.Application.Schools.Queries;
using AzuliaWhiteLabel.Application.Tenants;
using AzuliaWhiteLabel.Infrastructure.Persistence;
using AzuliaWhiteLabel.Infrastructure.Persistence.Access;
using AzuliaWhiteLabel.Infrastructure.Persistence.Branding;
using AzuliaWhiteLabel.Infrastructure.Storage;
using Amazon.Runtime;
using Amazon.S3;
using AzuliaWhiteLabel.Infrastructure.Persistence.Diagnostics;
using AzuliaWhiteLabel.Infrastructure.Persistence.Members;
using AzuliaWhiteLabel.Infrastructure.Persistence.Profiles;
using AzuliaWhiteLabel.Infrastructure.Persistence.Schools;
using AzuliaWhiteLabel.Infrastructure.Persistence.Tenants;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AzuliaWhiteLabel.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        DapperConfiguration.Apply();

        var connectionString = configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException(
                "Connection string 'Database' is not configured (env var ConnectionStrings__Database).");

        // Created by the container (not passed as an instance) so it is disposed with the host, closing the pool.
        services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        services.AddScoped<DbSession>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<DbSession>());

        services.AddScoped<IDatabaseProbe, DatabaseProbe>();

        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<ITenantQueries, TenantQueries>();
        services.AddSingleton<TenantResolutionCache>();
        services.AddScoped<ITenantResolver, TenantResolver>();
        services.AddSingleton<TenantMembershipCache>();
        services.AddScoped<ITenantMembership, TenantMembership>();

        services.AddScoped<IAccessQueries, AccessQueries>();
        services.AddScoped<ISchoolRepository, SchoolRepository>();
        services.AddScoped<ISchoolQueries, SchoolQueries>();
        services.AddScoped<IAccessCacheInvalidator, AccessCacheInvalidator>();
        services.AddScoped<ITenantMemberRepository, TenantMemberRepository>();
        services.AddScoped<IProfileRepository, ProfileRepository>();

        services.AddScoped<IPersonalAccessTokenRepository, PersonalAccessTokenRepository>();
        services.AddScoped<IPersonalAccessTokenQueries, PersonalAccessTokenQueries>();
        services.AddScoped<IPersonalAccessTokenAuthenticator, PersonalAccessTokenAuthenticator>();

        services.AddScoped<ITenantBrandingRepository, TenantBrandingRepository>();
        services.AddScoped<IBrandingQueries, BrandingQueries>();
        services.AddSingleton<BrandingCache>();
        services.AddSingleton(CreateFileStorage(configuration));
        services.AddSingleton(CreateIdentityProvider(configuration));
        // Integrations (tasks 120–125): credentials encrypted with Integrations:CredentialKey.
        services.AddSingleton<AzuliaWhiteLabel.Application.Integrations.ICredentialProtector>(
            new Integrations.CredentialProtector(configuration["Integrations:CredentialKey"]));
        services.AddScoped<AzuliaWhiteLabel.Application.Integrations.IVendorConnectors, Integrations.VendorConnectors>();
        // Vendor connectors (tasks 122–125). Tecnofit's limit is per IP, so its limiter is shared by every school.
        foreach (var name in new[] { Integrations.Pacto.PactoConnector.HttpClientName, Integrations.Evo.EvoConnector.HttpClientName,
                     Integrations.Tecnofit.TecnofitConnector.HttpClientName, Integrations.NextFit.NextFitConnector.HttpClientName })
            services.AddHttpClient(name, client => client.Timeout = TimeSpan.FromSeconds(60));
        services.AddSingleton<Integrations.Tecnofit.TecnofitRateLimiter>(sp =>
            new Integrations.Tecnofit.TecnofitRateLimiter(sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<Integrations.Tecnofit.TecnofitTokenCache>();
        services.AddSingleton<AzuliaWhiteLabel.Application.Integrations.IVendorConnector, Integrations.Pacto.PactoConnector>();
        services.AddSingleton<AzuliaWhiteLabel.Application.Integrations.IVendorConnector, Integrations.Evo.EvoConnector>();
        services.AddSingleton<AzuliaWhiteLabel.Application.Integrations.IVendorConnector, Integrations.Tecnofit.TecnofitConnector>();
        services.AddSingleton<AzuliaWhiteLabel.Application.Integrations.IVendorConnector, Integrations.NextFit.NextFitConnector>();
        services.AddScoped<AzuliaWhiteLabel.Application.Integrations.ISchoolIntegrationRepository, Persistence.Integrations.SchoolIntegrationRepository>();
        services.AddScoped<AzuliaWhiteLabel.Application.Integrations.IReconciliationStore, Persistence.Integrations.ReconciliationStore>();
        services.AddScoped<AzuliaWhiteLabel.Application.Integrations.IReconciliationSchedule, Persistence.Integrations.ReconciliationSchedule>();

        services.AddSingleton<IFileLinks>(sp => new SignedFileLinks(FileSigningKey(configuration), sp.GetRequiredService<TimeProvider>()));

        services.AddScoped<IInvitationRepository, InvitationRepository>();
        services.AddScoped<IPasswordResetRepository, PasswordResetRepository>();
        services.AddScoped<IInvitationQueries, InvitationQueries>();
        services.AddScoped<ITeamQueries, TeamQueries>();

        services.AddScoped<IAudienceRepository, AudienceRepository>();
        services.AddScoped<ILevelRepository, LevelRepository>();
        services.AddScoped<EvaluationPeriodRepository>();
        services.AddScoped<IEvaluationPeriodRepository>(sp => sp.GetRequiredService<EvaluationPeriodRepository>());
        services.AddScoped<IEvaluationPeriodMaintenance>(sp => sp.GetRequiredService<EvaluationPeriodRepository>());
        services.AddScoped<ISchoolSettingsRepository, SchoolSettingsRepository>();
        services.AddScoped<IAcademicQueries, AcademicQueries>();
        services.AddScoped<IClassGroupRepository, ClassGroupRepository>();
        services.AddScoped<IClassVisibility, ClassVisibility>();
        services.AddScoped<IClassQueries, ClassQueries>();
        services.AddScoped<IStudentRepository, StudentRepository>();
        services.AddScoped<IEnrollmentRepository, EnrollmentRepository>();
        services.AddScoped<IStudentQueries, StudentQueries>();
        services.AddScoped<IClassSessionRepository, ClassSessionRepository>();
        services.AddScoped<IAttendanceQueries, AttendanceQueries>();
        services.AddScoped<IEvaluationModelRepository, EvaluationModelRepository>();
        services.AddScoped<IEvaluationRepository, EvaluationRepository>();
        services.AddScoped<ILevelHistoryRepository, LevelHistoryRepository>();
        services.AddScoped<IEvaluationQueries, EvaluationQueries>();
        services.AddScoped<NotificationStore>();
        services.AddScoped<INotificationStore>(sp => sp.GetRequiredService<NotificationStore>());
        services.AddScoped<INotificationRecipients>(sp => sp.GetRequiredService<NotificationStore>());
        services.AddScoped<IAlertGenerator, AlertGenerator>();
        services.AddScoped<AzuliaWhiteLabel.Application.Wall.IWallStore, Persistence.Wall.WallStore>();
        services.AddScoped<AzuliaWhiteLabel.Application.Content.IContentStore, Persistence.Content.ContentStore>();
        services.AddScoped<AzuliaWhiteLabel.Application.Students.IStudentHistoryStore, Persistence.Students.StudentHistoryStore>();
        services.AddScoped<AzuliaWhiteLabel.Application.Students.IStudentRetentionStore, Persistence.Students.StudentRetentionStore>();
        services.AddScoped<AzuliaWhiteLabel.Application.Certification.ICertificationStore, Persistence.Certification.CertificationStore>();
        services.AddScoped<AzuliaWhiteLabel.Application.Documents.IDocumentTemplateStore, Persistence.Documents.DocumentTemplateStore>();
        services.AddSingleton<AzuliaWhiteLabel.Application.Documents.IPdfRenderer, Documents.QuestPdfRenderer>();
        services.AddSingleton<AzuliaWhiteLabel.Application.Reports.ISpreadsheet, Documents.ClosedXmlSpreadsheet>();
        services.AddSingleton<AzuliaWhiteLabel.Application.Students.ISpreadsheetReader, Documents.SpreadsheetReader>();
        services.AddScoped<AzuliaWhiteLabel.Application.Students.IStudentImportStore, Persistence.Students.StudentImportStore>();
        services.AddScoped<AzuliaWhiteLabel.Application.Reports.IReportQueries, Persistence.Reports.ReportQueries>();
        services.AddScoped<AzuliaWhiteLabel.Application.Dashboard.IDashboardQueries, Persistence.Dashboard.DashboardQueries>();
        AddDomainHosting(services, configuration);
        services.AddScoped<PlatformQueries>();
        services.AddScoped<IPlatformQueries>(sp => sp.GetRequiredService<PlatformQueries>());
        services.AddScoped<IPlatformAdmins>(sp => sp.GetRequiredService<PlatformQueries>());

        // Routines (task 033): always runnable on demand; scheduled only with Jobs:Enabled=true (off by default).
        services.AddSingleton<IJobTrigger, JobTrigger>();
        if (configuration.GetValue("Jobs:Enabled", false))
            services.AddHostedService<JobScheduler>();

        services.AddSingleton(TimeProvider.System);
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

        return services;
    }

    // Vercel:Token (secret) and Vercel:ProjectId (frontend project; Vercel:TeamId when it belongs to a team) register the
    // clients' custom domains (task 014). Without them (development, tests), custom domains are refused.
    private static void AddDomainHosting(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("Vercel");
        if (string.IsNullOrWhiteSpace(section["Token"]) || string.IsNullOrWhiteSpace(section["ProjectId"]))
        {
            services.AddSingleton<IDomainHosting, UnconfiguredDomainHosting>();
            return;
        }

        services.AddSingleton(new VercelOptions(section["Token"]!, section["ProjectId"]!, section["TeamId"]));
        services.AddHttpClient<IDomainHosting, VercelDomainHosting>(VercelDomainHosting.HttpClientName, client =>
        {
            client.BaseAddress = new Uri("https://api.vercel.com/");
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", section["Token"]);
        });
    }

    // Files:SigningKey signs the temporary file links; every API instance must share it. Without it (development),
    // a random key per process: links stop working after a restart, which is fine locally.
    private static byte[] FileSigningKey(IConfiguration configuration)
    {
        var key = configuration["Files:SigningKey"];
        return string.IsNullOrWhiteSpace(key)
            ? System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)
            : System.Text.Encoding.UTF8.GetBytes(key);
    }

    // Auth:ServiceKey (service_role, server only) enables account creation and password changes.
    private static IIdentityProvider CreateIdentityProvider(IConfiguration configuration)
    {
        var authority = configuration["Auth:Authority"];
        var key = configuration["Auth:ServiceKey"];
        if (string.IsNullOrWhiteSpace(authority) || string.IsNullOrWhiteSpace(key))
            return new UnconfiguredIdentityProvider();

        var http = new HttpClient { BaseAddress = new Uri(authority.TrimEnd('/') + "/") };
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
        http.DefaultRequestHeaders.Add("apikey", key);
        return new SupabaseIdentityProvider(http);
    }

    // Storage:Provider "R2" (production: private Cloudflare R2 bucket, S3 access key from the environment) or "Local"
    // (default: development and tests, files under Storage:LocalRoot). Storage:Endpoint overrides the R2 endpoint built
    // from Storage:AccountId (any S3-compatible server, e.g. MinIO in the integration tests).
    private static IFileStorage CreateFileStorage(IConfiguration configuration)
    {
        var section = configuration.GetSection("Storage");
        if (!string.Equals(section["Provider"], "R2", StringComparison.OrdinalIgnoreCase))
            return new LocalFileStorage(section["LocalRoot"] ?? Path.Combine(Path.GetTempPath(), "azulia-wl-storage"));

        var endpoint = section["Endpoint"]
            ?? (section["AccountId"] is { Length: > 0 } accountId
                ? $"https://{accountId}.r2.cloudflarestorage.com"
                : throw new InvalidOperationException("Storage:AccountId is not configured (env var Storage__AccountId)."));
        var accessKeyId = section["AccessKeyId"]
            ?? throw new InvalidOperationException("Storage:AccessKeyId is not configured (env var Storage__AccessKeyId).");
        var secretAccessKey = section["SecretAccessKey"]
            ?? throw new InvalidOperationException("Storage:SecretAccessKey is not configured (env var Storage__SecretAccessKey).");
        var bucket = section["Bucket"] ?? throw new InvalidOperationException("Storage:Bucket is not configured.");

        var s3 = new AmazonS3Client(new BasicAWSCredentials(accessKeyId, secretAccessKey), new AmazonS3Config
        {
            ServiceURL = endpoint,
            ForcePathStyle = true,
            AuthenticationRegion = "auto",
            // R2 does not need the SDK's default request checksums; send them only when an operation requires one.
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        });
        return new R2FileStorage(s3, bucket, signPayload: !endpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
    }
}
