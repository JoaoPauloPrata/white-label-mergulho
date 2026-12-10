namespace AzuliaWhiteLabel.Application.Common.Interfaces;

/// <summary>Authenticated user of the current request (Supabase Auth user id from the validated token).</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>Throws when the request is anonymous.</summary>
    Guid UserId { get; }

    /// <summary>E-mail from the token, when present.</summary>
    string? Email { get; }
}
