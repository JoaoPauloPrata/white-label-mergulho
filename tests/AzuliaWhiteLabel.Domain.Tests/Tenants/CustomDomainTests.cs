using AzuliaWhiteLabel.Domain.Tenants;

namespace AzuliaWhiteLabel.Domain.Tests.Tenants;

/// <summary>Custom domains and the primary host (task 014).</summary>
public class CustomDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private static Tenant NewTenant() => Tenant.Create("Escola Azul", "escola-azul", "azul.plataforma.com.br", Now).Value;

    private static HostName Host(string value) => HostName.Create(value).Value;

    [Fact]
    public void The_first_host_is_a_serving_platform_host_and_the_primary()
    {
        var tenant = NewTenant();

        var host = Assert.Single(tenant.HostEntries);
        Assert.False(host.IsCustom);
        Assert.True(host.IsVerified);
        Assert.Equal(Host("azul.plataforma.com.br"), tenant.PrimaryHost);
    }

    [Fact]
    public void A_custom_domain_starts_pending_and_is_normalized()
    {
        var tenant = NewTenant();

        var added = tenant.AddCustomDomain("App.EscolaAzul.com.br.", Now.AddHours(1));

        Assert.Equal(Host("app.escolaazul.com.br"), added.Value);
        var entry = tenant.HostEntries.Single(h => h.IsCustom);
        Assert.False(entry.IsVerified);
        Assert.Equal(Now.AddHours(1), tenant.UpdatedAt);
        Assert.Equal(TenantErrors.HostAlreadyRegistered, tenant.AddCustomDomain("app.escolaazul.com.br", Now).Error);
        Assert.Equal(TenantErrors.HostInvalid, tenant.AddCustomDomain("sem-ponto", Now).Error);
    }

    [Fact]
    public void Only_a_verified_domain_can_become_primary()
    {
        var tenant = NewTenant();
        var domain = tenant.AddCustomDomain("app.escolaazul.com.br", Now).Value;

        Assert.Equal(TenantErrors.HostNotVerified, tenant.SetPrimaryHost(domain, Now).Error);

        Assert.True(tenant.MarkHostVerified(domain, Now.AddHours(2)).IsSuccess);
        Assert.True(tenant.SetPrimaryHost(domain, Now.AddHours(2)).IsSuccess);
        Assert.Equal(domain, tenant.PrimaryHost);
        Assert.Equal(Now.AddHours(2), tenant.HostEntries.Single(h => h.IsCustom).VerifiedAt);
    }

    [Fact]
    public void Verifying_twice_keeps_the_first_date()
    {
        var tenant = NewTenant();
        var domain = tenant.AddCustomDomain("app.escolaazul.com.br", Now).Value;

        tenant.MarkHostVerified(domain, Now.AddHours(1));
        tenant.MarkHostVerified(domain, Now.AddHours(5));

        Assert.Equal(Now.AddHours(1), tenant.HostEntries.Single(h => h.IsCustom).VerifiedAt);
    }

    [Fact]
    public void The_primary_host_cannot_be_removed_and_the_others_can()
    {
        var tenant = NewTenant();
        var domain = tenant.AddCustomDomain("app.escolaazul.com.br", Now).Value;

        Assert.Equal(TenantErrors.PrimaryHostRemoval, tenant.RemoveHost(tenant.PrimaryHost, Now).Error);

        var removed = tenant.RemoveHost(domain, Now.AddHours(3));
        Assert.True(removed.Value.IsCustom);
        Assert.Single(tenant.HostEntries);
        Assert.Equal(TenantErrors.HostNotFound, tenant.RemoveHost(domain, Now).Error);
    }

    [Fact]
    public void Unknown_hosts_are_reported()
    {
        var tenant = NewTenant();

        Assert.Equal(TenantErrors.HostNotFound, tenant.MarkHostVerified(Host("outro.com.br"), Now).Error);
        Assert.Equal(TenantErrors.HostNotFound, tenant.SetPrimaryHost(Host("outro.com.br"), Now).Error);
    }
}
