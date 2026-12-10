namespace AzuliaWhiteLabel.Application.Common.Interfaces;

/// <summary>Authenticated user of the current request.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>Throws when the request is anonymous.</summary>
    Guid UserId { get; }
}
