using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace AzuliaWhiteLabel.Api.Tests.Infrastructure;

/// <summary>Runs the real API (Development environment) against the test container.</summary>
public sealed class ApiFactory(PostgresFixture postgres) : WebApplicationFactory<Program>
{
    /// <summary>Accounts created by the API (invitations, password resets) during the test.</summary>
    public FakeIdentityProvider Identity { get; } = new();

    /// <summary>Extra test services (e.g. a fake vendor connector), applied after the API's own.</summary>
    public Action<IServiceCollection>? TestServices { get; init; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Program reads the connection string while building services, before the factory's
        // configuration sources apply, so it goes in through the environment. This also keeps a
        // local .env from pointing the tests at a real database (DotEnv never overrides).
        Environment.SetEnvironmentVariable("ConnectionStrings__Database", postgres.ConnectionString);
        Environment.SetEnvironmentVariable("RateLimits__CodeAttempts", "100000"); // every test request shares one client
        // Local disk unless the test chose a provider (R2StorageTests), so a local .env never reaches the real bucket.
        if (Environment.GetEnvironmentVariable("Storage__Provider") is null)
            Environment.SetEnvironmentVariable("Storage__Provider", "Local");
        Environment.SetEnvironmentVariable("Integrations__CredentialKey", "integration-tests-credential-key");
        builder.UseEnvironment("Development");

        // Trust the test signing key instead of the Supabase project's keys (no network in tests).
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<AzuliaWhiteLabel.Application.Common.Interfaces.IIdentityProvider>(Identity);
            // MCP tools call the API over loopback: in tests, straight into the in-memory server.
            services.AddHttpClient(AzuliaWhiteLabel.Api.Mcp.ApiLoopback.ClientName)
                .ConfigurePrimaryHttpMessageHandler(() => Server.CreateHandler());
            TestServices?.Invoke(services);
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = TestAuth.Issuer };
                configuration.SigningKeys.Add(TestAuth.SigningKey);

                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
                options.TokenValidationParameters.ValidIssuer = TestAuth.Issuer;
                options.TokenValidationParameters.ValidAudience = TestAuth.Audience;
            });
        });
    }

    /// <summary>Client on <paramref name="host"/> (the tenant), optionally signed in as <paramref name="userId"/>.</summary>
    public HttpClient ClientFor(string host, Guid? userId = null, string? token = null)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri($"http://{host}") });

        token ??= userId is { } id ? TestAuth.TokenFor(id) : null;
        if (token is not null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }
}
