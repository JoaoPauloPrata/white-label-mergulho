using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.AccessTokens;
using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.AccessTokens;

/// <summary>The signed-in user issues a token for this tenant. The plain token is in the result, once.</summary>
/// <param name="ValidityDays">7, 30, 90 or 365.</param>
public sealed record CreatePersonalAccessTokenCommand(string? Name, int ValidityDays)
    : ICommand<Result<CreatedPersonalAccessTokenDto>>;

/// <summary>The user revokes one of the own tokens.</summary>
public sealed record RevokePersonalAccessTokenCommand(Guid Id) : ICommand<Result>;

/// <summary>Tokens of the signed-in user on this tenant, newest first.</summary>
public sealed record ListMyPersonalAccessTokensQuery : IQuery<Result<IReadOnlyList<PersonalAccessTokenDto>>>;

internal sealed class CreatePersonalAccessTokenHandler(
    IPersonalAccessTokenRepository tokens, ICurrentUser currentUser, ITenantContext tenant, TimeProvider clock)
    : ICommandHandler<CreatePersonalAccessTokenCommand, Result<CreatedPersonalAccessTokenDto>>
{
    public async ValueTask<Result<CreatedPersonalAccessTokenDto>> Handle(
        CreatePersonalAccessTokenCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (await tokens.CountActiveAsync(currentUser.UserId, now, ct) >= PersonalAccessToken.MaxActivePerUser)
            return Result.Failure<CreatedPersonalAccessTokenDto>(AccessTokenErrors.LimitReached);

        var issued = PersonalAccessToken.Issue(tenant.TenantId, currentUser.UserId, command.Name, command.ValidityDays, now);
        if (issued.IsFailure) return Result.Failure<CreatedPersonalAccessTokenDto>(issued.Error);

        var (token, plain) = issued.Value;
        await tokens.AddAsync(token, ct);
        return Result.Success(new CreatedPersonalAccessTokenDto(token.Id, plain, token.ExpiresAt));
    }
}

internal sealed class RevokePersonalAccessTokenHandler(
    IPersonalAccessTokenRepository tokens, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<RevokePersonalAccessTokenCommand, Result>
{
    public async ValueTask<Result> Handle(RevokePersonalAccessTokenCommand command, CancellationToken ct)
    {
        // Someone else's token answers like a missing one.
        var token = await tokens.GetAsync(command.Id, ct);
        if (token is null || token.UserId != currentUser.UserId)
            return Result.Failure(AccessTokenErrors.NotFound);

        token.Revoke(clock.GetUtcNow());
        await tokens.UpdateAsync(token, ct);
        return Result.Success();
    }
}

internal sealed class ListMyPersonalAccessTokensHandler(IPersonalAccessTokenQueries queries, ICurrentUser currentUser)
    : IQueryHandler<ListMyPersonalAccessTokensQuery, Result<IReadOnlyList<PersonalAccessTokenDto>>>
{
    public async ValueTask<Result<IReadOnlyList<PersonalAccessTokenDto>>> Handle(
        ListMyPersonalAccessTokensQuery query, CancellationToken ct)
        => Result.Success(await queries.ListAsync(currentUser.UserId, ct));
}
