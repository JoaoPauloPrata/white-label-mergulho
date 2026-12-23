using AzuliaWhiteLabel.Api.Tests.Infrastructure;

namespace AzuliaWhiteLabel.Api.Tests.Http;

/// <summary>Security headers on every response and CORS closed to unknown origins (task 130).</summary>
[Collection(PostgresCollection.Name)]
public sealed class SecurityHeadersTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/api/tenant")]
    [InlineData("/api/students")]
    public async Task Every_response_carries_the_security_headers(string path)
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");

        var response = await _factory.ClientFor(tenant.Hosts[0].Value).GetAsync(path);

        Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
        Assert.Equal("DENY", Header(response, "X-Frame-Options"));
        Assert.Equal("no-referrer", Header(response, "Referrer-Policy"));
    }

    [Fact]
    public async Task Cors_does_not_answer_an_unknown_origin()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/students");
        request.Headers.Add("Origin", "https://evil.example");
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "authorization");

        var response = await _factory.ClientFor(tenant.Hosts[0].Value).SendAsync(request);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    private static string? Header(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) ? values.Single()
            : response.Content.Headers.TryGetValues(name, out var content) ? content.Single() : null;

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
