using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AzuliaWhiteLabel.Api.Tests.Infrastructure;

/// <summary>Runs the real API (Development environment) against the test container.</summary>
public sealed class ApiFactory(PostgresFixture postgres) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Program reads the connection string while building services, before the factory's
        // configuration sources apply, so it goes in through the environment. This also keeps a
        // local .env from pointing the tests at a real database (DotEnv never overrides).
        Environment.SetEnvironmentVariable("ConnectionStrings__Database", postgres.ConnectionString);
        builder.UseEnvironment("Development");
    }
}
