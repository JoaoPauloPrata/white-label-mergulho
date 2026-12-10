namespace AzuliaWhiteLabel.Domain.Common;

public static class AuthErrors
{
    /// <summary>No valid session token (missing, expired or with a bad signature).</summary>
    public static readonly Error Unauthenticated = Error.Unauthorized("Auth.Unauthenticated");

    /// <summary>Valid token, but the user does not belong to the tenant of the request host.</summary>
    public static readonly Error NotTenantMember = Error.Forbidden("Auth.NotTenantMember");
}
