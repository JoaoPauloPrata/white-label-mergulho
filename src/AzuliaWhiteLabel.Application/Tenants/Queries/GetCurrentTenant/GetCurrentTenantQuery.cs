using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Tenants.Queries.GetCurrentTenant;

/// <summary>The tenant resolved from the request host.</summary>
public sealed record GetCurrentTenantQuery : IQuery<Result<CurrentTenantDto>>;
