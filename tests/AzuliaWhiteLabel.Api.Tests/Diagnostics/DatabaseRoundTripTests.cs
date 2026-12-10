using System.Net;
using System.Net.Http.Json;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Diagnostics;

namespace AzuliaWhiteLabel.Api.Tests.Diagnostics;

[Collection(PostgresCollection.Name)]
public sealed class DatabaseRoundTripTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        _client = _factory.CreateClient();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Health_reports_database_up()
    {
        var response = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Command_runs_inside_a_transaction_per_request()
    {
        var first = await PostRoundTripAsync();
        var second = await PostRoundTripAsync();

        Assert.True(first.InTransaction);
        Assert.NotEqual(first.TransactionId, second.TransactionId);
        Assert.Equal(new TimeOnly(8, 0), first.WallClockTime);
    }

    private async Task<DatabaseRoundTripDto> PostRoundTripAsync()
    {
        var response = await _client.PostAsync("/api/diagnostics/database-round-trip", content: null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DatabaseRoundTripDto>())!;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }
}
