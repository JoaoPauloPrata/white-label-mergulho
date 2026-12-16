using AzuliaWhiteLabel.Domain.Schools;

namespace AzuliaWhiteLabel.Application.Schools;

/// <summary>Write side of <see cref="School"/>. Every statement is filtered by the request tenant.</summary>
public interface ISchoolRepository
{
    Task<School?> GetByIdAsync(Guid id, CancellationToken ct);
    Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct);
    Task AddAsync(School school, CancellationToken ct);
    Task UpdateAsync(School school, CancellationToken ct);
}
