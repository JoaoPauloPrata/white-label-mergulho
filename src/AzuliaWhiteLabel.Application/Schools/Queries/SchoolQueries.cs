using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Schools;
using Mediator;

namespace AzuliaWhiteLabel.Application.Schools.Queries;

public interface ISchoolQueries
{
    /// <summary>Schools of the request tenant, optionally filtered by name or city.</summary>
    Task<IReadOnlyList<SchoolListItemDto>> ListAsync(string? search, CancellationToken ct);

    Task<SchoolDto?> GetAsync(Guid id, CancellationToken ct);
}

/// <param name="Managers">Names of the active managers of the school.</param>
public sealed record SchoolListItemDto(
    Guid Id, string Name, string? City, string? State, string Kind, string Status,
    IReadOnlyList<string> Managers);

public sealed record SchoolDto(
    Guid Id, string Name, string? City, string? State, string? ZipCode, string Kind, string Status);

/// <summary>Schools of the tenant (tenant admins).</summary>
public sealed record ListSchoolsQuery(string? Search) : IQuery<Result<IReadOnlyList<SchoolListItemDto>>>;

/// <summary>The school of the request scope (any role of the school).</summary>
public sealed record GetCurrentSchoolQuery : IQuery<Result<SchoolDto>>;

internal sealed class ListSchoolsHandler(ISchoolQueries queries)
    : IQueryHandler<ListSchoolsQuery, Result<IReadOnlyList<SchoolListItemDto>>>
{
    public async ValueTask<Result<IReadOnlyList<SchoolListItemDto>>> Handle(ListSchoolsQuery query, CancellationToken ct)
        => Result.Success(await queries.ListAsync(query.Search, ct));
}

internal sealed class GetCurrentSchoolHandler(ISchoolQueries queries, ISchoolScope scope)
    : IQueryHandler<GetCurrentSchoolQuery, Result<SchoolDto>>
{
    public async ValueTask<Result<SchoolDto>> Handle(GetCurrentSchoolQuery query, CancellationToken ct)
        => await queries.GetAsync(scope.SchoolId, ct) is { } school
            ? Result.Success(school)
            : Result.Failure<SchoolDto>(SchoolErrors.NotFound);
}
