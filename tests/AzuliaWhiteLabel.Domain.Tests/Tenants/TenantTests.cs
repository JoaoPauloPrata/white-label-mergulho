using AzuliaWhiteLabel.Domain.Tenants;

namespace AzuliaWhiteLabel.Domain.Tests.Tenants;

public class TenantTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static Tenant NewTenant() => Tenant.Create("Escola Azul", "escola-azul", "azul.exemplo.com", Now).Value;

    [Fact]
    public void Create_starts_active_with_normalized_host()
    {
        var result = Tenant.Create("  Escola Azul ", "escola-azul", "Azul.Exemplo.com", Now);

        Assert.True(result.IsSuccess);
        var tenant = result.Value;
        Assert.NotEqual(Guid.Empty, tenant.Id);
        Assert.Equal("Escola Azul", tenant.Name);
        Assert.Equal(TenantStatus.Active, tenant.Status);
        Assert.Equal(["azul.exemplo.com"], tenant.Hosts.Select(h => h.Value));
        Assert.Equal(Now, tenant.CreatedAt);
    }

    [Fact]
    public void Only_the_platform_slug_marks_the_platform_operator_tenant()
    {
        Assert.False(NewTenant().IsPlatformOperator);
        Assert.True(Tenant.Create("Operação", Tenant.PlatformOperatorSlug, "painel.exemplo.com", Now).Value.IsPlatformOperator);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_requires_name(string name)
    {
        Assert.Equal(TenantErrors.NameInvalid, Tenant.Create(name, "escola-azul", "azul.exemplo.com", Now).Error);
    }

    [Fact]
    public void Create_limits_name_to_200_characters()
    {
        var result = Tenant.Create(new string('a', 201), "escola-azul", "azul.exemplo.com", Now);

        Assert.Equal(TenantErrors.NameInvalid, result.Error);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("Escola")]
    [InlineData("-escola")]
    [InlineData("escola-")]
    [InlineData("escola_azul")]
    public void Create_rejects_invalid_slug(string slug)
    {
        Assert.Equal(TenantErrors.SlugInvalid, Tenant.Create("Escola", slug, "azul.exemplo.com", Now).Error);
    }

    [Fact]
    public void Create_rejects_invalid_host()
    {
        Assert.Equal(TenantErrors.HostInvalid, Tenant.Create("Escola", "escola", "localhost", Now).Error);
    }

    [Fact]
    public void AddHost_appends_and_rejects_duplicates()
    {
        var tenant = NewTenant();
        var later = Now.AddHours(1);

        Assert.True(tenant.AddHost("escola-azul.com.br", later).IsSuccess);
        Assert.Equal(TenantErrors.HostAlreadyRegistered, tenant.AddHost("ESCOLA-AZUL.com.br", later).Error);
        Assert.Equal(2, tenant.Hosts.Count);
        Assert.Equal(later, tenant.UpdatedAt);
    }

    [Fact]
    public void Suspend_and_reactivate_toggle_status_once()
    {
        var tenant = NewTenant();

        Assert.True(tenant.Suspend(Now).IsSuccess);
        Assert.Equal(TenantStatus.Suspended, tenant.Status);
        Assert.Equal(TenantErrors.AlreadySuspended, tenant.Suspend(Now).Error);

        Assert.True(tenant.Reactivate(Now).IsSuccess);
        Assert.Equal(TenantStatus.Active, tenant.Status);
        Assert.Equal(TenantErrors.NotSuspended, tenant.Reactivate(Now).Error);
    }
}
