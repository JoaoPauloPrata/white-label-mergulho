using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Tenants;

public static class TenantErrors
{
    public static readonly Error NameInvalid = Error.Validation("Tenant.NameInvalid");
    public static readonly Error SlugInvalid = Error.Validation("Tenant.SlugInvalid");
    public static readonly Error HostInvalid = Error.Validation("Tenant.HostInvalid");
    public static readonly Error HostAlreadyRegistered = Error.Conflict("Tenant.HostAlreadyRegistered");
    public static readonly Error HostNotFound = Error.NotFound("Tenant.HostNotFound");
    public static readonly Error HostNotVerified = Error.BusinessRule("Tenant.HostNotVerified");
    public static readonly Error PrimaryHostRemoval = Error.BusinessRule("Tenant.PrimaryHostRemoval");
    public static readonly Error NotFound = Error.NotFound("Tenant.NotFound");
    public static readonly Error Suspended = Error.Forbidden("Tenant.Suspended");
    public static readonly Error AlreadySuspended = Error.BusinessRule("Tenant.AlreadySuspended");
    public static readonly Error NotSuspended = Error.BusinessRule("Tenant.NotSuspended");
}
