using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Users.Queries.GetCurrentUser;

internal sealed class GetCurrentUserHandler(ICurrentUser currentUser)
    : IQueryHandler<GetCurrentUserQuery, Result<CurrentUserDto>>
{
    public ValueTask<Result<CurrentUserDto>> Handle(GetCurrentUserQuery query, CancellationToken ct)
        => ValueTask.FromResult(Result.Success(new CurrentUserDto(currentUser.UserId, currentUser.Email)));
}
