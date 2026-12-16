using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Users.Queries.GetCurrentUser;

/// <summary>The signed-in user, already checked as a member of the request tenant.</summary>
public sealed record GetCurrentUserQuery : IQuery<Result<CurrentUserDto>>;

public sealed record CurrentUserDto(Guid Id, string? Email);
