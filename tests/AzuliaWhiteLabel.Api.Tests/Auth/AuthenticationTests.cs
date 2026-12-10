using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Users.Queries.GetCurrentUser;
using Microsoft.IdentityModel.Tokens;

namespace AzuliaWhiteLabel.Api.Tests.Auth;

[Collection(PostgresCollection.Name)]
public sealed class AuthenticationTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Member_with_valid_token_gets_its_user()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Escola Azul");
        var userId = Guid.NewGuid();
        await TenantSeeder.AddMemberAsync(postgres.ConnectionString, tenant.Id, userId);

        var token = TestAuth.TokenFor(userId, email: "ana@exemplo.com");
        var me = await _factory.ClientFor(tenant.Hosts[0].Value, token: token)
            .GetFromJsonAsync<CurrentUserDto>("/api/me");

        Assert.Equal(new CurrentUserDto(userId, "ana@exemplo.com"), me);
    }

    [Fact]
    public async Task Member_of_one_tenant_is_refused_on_the_host_of_another()
    {
        var blue = await TenantSeeder.CreateAsync(_factory.Services, "Escola Azul");
        var red = await TenantSeeder.CreateAsync(_factory.Services, "Escola Vermelha");
        var userId = Guid.NewGuid();
        await TenantSeeder.AddMemberAsync(postgres.ConnectionString, blue.Id, userId);

        var onBlue = await _factory.ClientFor(blue.Hosts[0].Value, userId).GetAsync("/api/me");
        var onRed = await _factory.ClientFor(red.Hosts[0].Value, userId).GetAsync("/api/me");

        Assert.Equal(HttpStatusCode.OK, onBlue.StatusCode);
        await AssertProblemAsync(onRed, HttpStatusCode.Forbidden, "Auth.NotTenantMember");
    }

    [Fact]
    public async Task Missing_token_is_401()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Escola Azul");

        var response = await _factory.ClientFor(tenant.Hosts[0].Value).GetAsync("/api/me");

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Auth.Unauthenticated");
    }

    public static TheoryData<string> InvalidTokens => new()
    {
        "expired",
        "wrong-signature",
        "wrong-audience",
        "garbage"
    };

    [Theory]
    [MemberData(nameof(InvalidTokens))]
    public async Task Invalid_token_is_401_even_for_a_member(string kind)
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Escola Azul");
        var userId = Guid.NewGuid();
        await TenantSeeder.AddMemberAsync(postgres.ConnectionString, tenant.Id, userId);

        var token = kind switch
        {
            "expired" => TestAuth.TokenFor(userId, expires: DateTime.UtcNow.AddMinutes(-5)),
            "wrong-signature" => TestAuth.TokenFor(userId,
                signingKey: new ECDsaSecurityKey(ECDsa.Create(ECCurve.NamedCurves.nistP256)) { KeyId = "test-key" }),
            "wrong-audience" => TestAuth.TokenFor(userId, audience: "anon"),
            _ => "not-a-jwt"
        };

        var response = await _factory.ClientFor(tenant.Hosts[0].Value, token: token).GetAsync("/api/me");

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Auth.Unauthenticated");
    }

    [Fact]
    public async Task Anonymous_endpoints_stay_open()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Escola Azul");
        var client = _factory.ClientFor(tenant.Hosts[0].Value);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/tenant")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
