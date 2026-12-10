using AzuliaWhiteLabel.Domain.Tenants;

namespace AzuliaWhiteLabel.Domain.Tests.Tenants;

public class HostNameTests
{
    [Theory]
    [InlineData("escola.exemplo.com.br", "escola.exemplo.com.br")]
    [InlineData("  Escola.Exemplo.COM  ", "escola.exemplo.com")]
    [InlineData("escola.exemplo.com.", "escola.exemplo.com")]
    [InlineData("tenant-a.localhost", "tenant-a.localhost")]
    [InlineData("xn--mergulho-7ra.com.br", "xn--mergulho-7ra.com.br")]
    public void Normalizes_valid_hosts(string raw, string expected)
    {
        var host = HostName.Create(raw);

        Assert.True(host.IsSuccess);
        Assert.Equal(expected, host.Value.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("localhost")]
    [InlineData("escola..com")]
    [InlineData("-escola.com")]
    [InlineData("escola-.com")]
    [InlineData("escola.com:3000")]
    [InlineData("escola_a.com")]
    [InlineData("mergulhão.com.br")]
    [InlineData("http://escola.com")]
    public void Rejects_invalid_hosts(string? raw)
    {
        var host = HostName.Create(raw);

        Assert.True(host.IsFailure);
        Assert.Equal(TenantErrors.HostInvalid, host.Error);
    }

    [Fact]
    public void Rejects_label_longer_than_63_characters()
    {
        Assert.True(HostName.Create($"{new string('a', 64)}.com").IsFailure);
        Assert.True(HostName.Create($"{new string('a', 63)}.com").IsSuccess);
    }
}
