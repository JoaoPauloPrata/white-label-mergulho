using AzuliaWhiteLabel.Application.Access;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Diagnostics;
using AzuliaWhiteLabel.Application.Members;
using AzuliaWhiteLabel.Application.Profiles;
using AzuliaWhiteLabel.Application.Schools;
using AzuliaWhiteLabel.Application.Schools.Queries;
using AzuliaWhiteLabel.Application.Tenants;
using AzuliaWhiteLabel.Infrastructure.Persistence;
using AzuliaWhiteLabel.Infrastructure.Persistence.Access;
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

        services.AddSingleton(NpgsqlDataSource.Create(connectionString));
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

        services.AddSingleton(TimeProvider.System);
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

        return services;
    }
}
