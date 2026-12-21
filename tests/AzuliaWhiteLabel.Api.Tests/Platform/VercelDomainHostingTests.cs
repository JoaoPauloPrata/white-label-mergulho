using System.Net;
using AzuliaWhiteLabel.Api.Tests.Integrations;
using AzuliaWhiteLabel.Application.Platform;
using AzuliaWhiteLabel.Domain.Tenants;
using AzuliaWhiteLabel.Infrastructure.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace AzuliaWhiteLabel.Api.Tests.Platform;

/// <summary>The Vercel adapter of task 014 against an in-memory Vercel API.</summary>
public sealed class VercelDomainHostingTests
{
    private const string Project = "prj_front";
    private readonly FakeVendorServer _vercel = new();

    private VercelDomainHosting Hosting(string? teamId = "team_1") => new(
        new HttpClient(_vercel) { BaseAddress = new Uri("https://api.vercel.com/") },
        new VercelOptions("token", Project, teamId), NullLogger<VercelDomainHosting>.Instance);

    private static HostName Host(string value) => HostName.Create(value).Value;

    private static string DomainPath(string host) => $"/v9/projects/{Project}/domains/{host}";

    [Fact]
    public async Task Adds_the_domain_to_the_project_of_the_team()
    {
        _vercel.On("POST", $"/v10/projects/{Project}/domains", _ => FakeVendorServer.Json(new { name = "app.escola.com.br" }));

        var result = await Hosting().AddAsync(Host("app.escola.com.br"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var request = Assert.Single(_vercel.Requests);
        Assert.Equal("team_1", FakeVendorServer.Query(request, "teamId"));
    }

    [Fact]
    public async Task A_conflict_is_fine_when_the_project_already_has_the_domain()
    {
        _vercel.On("POST", $"/v10/projects/{Project}/domains", _ => FakeVendorServer.Status(HttpStatusCode.Conflict))
            .Get(DomainPath("app.escola.com.br"), new { name = "app.escola.com.br", verified = true });

        Assert.True((await Hosting().AddAsync(Host("app.escola.com.br"), CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task A_conflict_with_another_project_is_reported()
    {
        _vercel.On("POST", $"/v10/projects/{Project}/domains", _ => FakeVendorServer.Status(HttpStatusCode.Conflict));

        var result = await Hosting().AddAsync(Host("app.escola.com.br"), CancellationToken.None);

        Assert.Equal(DomainHostingErrors.InUseElsewhere, result.Error);
    }

    [Fact]
    public async Task A_bad_request_is_a_rejected_domain_and_other_failures_are_unavailable()
    {
        _vercel.On("POST", $"/v10/projects/{Project}/domains", _ => FakeVendorServer.Status(HttpStatusCode.BadRequest));
        Assert.Equal(DomainHostingErrors.Rejected, (await Hosting().AddAsync(Host("x.escola.com.br"), CancellationToken.None)).Error);

        _vercel.On("POST", $"/v10/projects/{Project}/domains", _ => FakeVendorServer.Status(HttpStatusCode.InternalServerError));
        Assert.Equal(DomainHostingErrors.Unavailable, (await Hosting().AddAsync(Host("x.escola.com.br"), CancellationToken.None)).Error);
    }

    [Fact]
    public async Task A_subdomain_waiting_for_dns_gets_the_recommended_cname_and_the_ownership_record()
    {
        const string host = "app.escola.com.br";
        _vercel.Get(DomainPath(host), new
            {
                name = host, apexName = "escola.com.br", verified = false,
                verification = new[] { new { type = "TXT", domain = "_vercel.escola.com.br", value = "vc-domain-verify=abc", reason = "pending" } }
            })
            .On("POST", $"{DomainPath(host)}/verify", _ => FakeVendorServer.Status(HttpStatusCode.BadRequest))
            .Get($"/v6/domains/{host}/config", new
            {
                misconfigured = true,
                recommendedCNAME = new object[] { new { rank = 2, value = "old.vercel-dns.com." }, new { rank = 1, value = "abc.vercel-dns-017.com." } }
            });

        var status = (await Hosting().CheckAsync(Host(host), CancellationToken.None)).Value;

        Assert.False(status.Ready);
        Assert.Equal(
            [
                new DnsRecordDto("CNAME", host, "abc.vercel-dns-017.com", "routing"),
                new DnsRecordDto("TXT", "_vercel.escola.com.br", "vc-domain-verify=abc", "ownership")
            ],
            status.Records);
        Assert.Single(_vercel.To($"{DomainPath(host)}/verify"));
        Assert.Equal(Project, FakeVendorServer.Query(_vercel.To($"/v6/domains/{host}/config").Single(), "projectIdOrName"));
    }

    [Fact]
    public async Task An_apex_domain_with_dns_in_place_is_ready_with_an_a_record()
    {
        const string host = "escola.com.br";
        _vercel.Get(DomainPath(host), new { name = host, apexName = host, verified = true })
            .Get($"/v6/domains/{host}/config", new
            {
                misconfigured = false, recommendedIPv4 = new[] { new { rank = 1, value = new[] { "216.198.79.1" } } }
            });

        var status = (await Hosting(teamId: null).CheckAsync(Host(host), CancellationToken.None)).Value;

        Assert.True(status.Ready);
        Assert.Equal([new DnsRecordDto("A", host, "216.198.79.1", "routing")], status.Records);
        Assert.Empty(_vercel.To($"{DomainPath(host)}/verify"));
        Assert.All(_vercel.Requests, r => Assert.Equal("", FakeVendorServer.Query(r, "teamId")));
    }

    [Fact]
    public async Task A_domain_missing_from_the_project_is_registered_again_when_checked()
    {
        const string host = "app.escola.com.br";
        var registered = false;
        _vercel.On("GET", DomainPath(host), _ => registered
                ? FakeVendorServer.Json(new { name = host, apexName = "escola.com.br", verified = true })
                : FakeVendorServer.Status(HttpStatusCode.NotFound))
            .On("POST", $"/v10/projects/{Project}/domains", _ =>
            {
                registered = true;
                return FakeVendorServer.Json(new { name = host });
            })
            .Get($"/v6/domains/{host}/config", new { misconfigured = false });

        var status = (await Hosting().CheckAsync(Host(host), CancellationToken.None)).Value;

        Assert.True(status.Ready);
        Assert.Equal(new DnsRecordDto("CNAME", host, "cname.vercel-dns.com", "routing"), status.Records.Single());
    }

    [Fact]
    public async Task Removing_a_domain_the_project_does_not_have_succeeds()
    {
        _vercel.On("DELETE", DomainPath("app.escola.com.br"), _ => FakeVendorServer.Status(HttpStatusCode.NotFound));

        Assert.True((await Hosting().RemoveAsync(Host("app.escola.com.br"), CancellationToken.None)).IsSuccess);
    }
}
