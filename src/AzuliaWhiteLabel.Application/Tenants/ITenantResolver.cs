using AzuliaWhiteLabel.Domain.Tenants;

namespace AzuliaWhiteLabel.Application.Tenants;

/// <summary>
/// Maps a request host to its tenant. Runs on every request, so implementations cache briefly:
/// a suspension or a new host may take a few seconds to apply.
/// </summary>
public interface ITenantResolver
{
    Task<ResolvedTenant?> ResolveAsync(HostName host, CancellationToken ct);
}

public sealed record ResolvedTenant(Guid Id, TenantStatus Status);
