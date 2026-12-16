using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Schools;
using AzuliaWhiteLabel.Domain.Schools;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Schools;

internal sealed class SchoolRepository(DbSession session, ITenantContext tenant) : ISchoolRepository
{
    public async Task<School?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        const string sql = """
            select id, tenant_id, name, city, state, zip_code, kind, status, created_at, updated_at
            from schools
            where tenant_id = @TenantId and id = @Id;
            """;

        var connection = await session.GetConnectionAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<SchoolRow>(new CommandDefinition(
            sql, new { tenant.TenantId, Id = id }, session.Transaction, cancellationToken: ct));

        return row?.ToDomain();
    }

    public async Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        const string sql = """
            select exists (
                select 1 from schools
                where tenant_id = @TenantId and lower(name) = lower(@Name) and id is distinct from @ExceptId
            );
            """;

        var connection = await session.GetConnectionAsync(ct);
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            sql, new { tenant.TenantId, Name = name.Trim(), ExceptId = exceptId }, session.Transaction, cancellationToken: ct));
    }

    public async Task AddAsync(School school, CancellationToken ct)
    {
        EnsureTenant(school);
        const string sql = """
            insert into schools (id, tenant_id, name, city, state, zip_code, kind, status, created_at, updated_at)
            values (@Id, @TenantId, @Name, @City, @State, @ZipCode, @Kind, @Status, @CreatedAt, @UpdatedAt);
            """;

        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            sql, SchoolRow.FromDomain(school), session.Transaction, cancellationToken: ct));
    }

    public async Task UpdateAsync(School school, CancellationToken ct)
    {
        EnsureTenant(school);
        const string sql = """
            update schools
            set name = @Name, city = @City, state = @State, zip_code = @ZipCode, kind = @Kind,
                status = @Status, updated_at = @UpdatedAt
            where tenant_id = @TenantId and id = @Id;
            """;

        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            sql, SchoolRow.FromDomain(school), session.Transaction, cancellationToken: ct));
    }

    private void EnsureTenant(School school)
    {
        if (school.TenantId != tenant.TenantId)
            throw new InvalidOperationException("The school belongs to another tenant.");
    }
}

internal sealed record SchoolRow(
    Guid Id, Guid TenantId, string Name, string? City, string? State, string? ZipCode, string Kind, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
{
    public School ToDomain() => School.Restore(
        Id, TenantId, Name, SchoolAddress.Restore(City, State, ZipCode),
        DbEnum.Parse<SchoolKind>(Kind), DbEnum.Parse<SchoolStatus>(Status), CreatedAt, UpdatedAt);

    public static SchoolRow FromDomain(School school) => new(
        school.Id, school.TenantId, school.Name, school.Address.City, school.Address.State, school.Address.ZipCode,
        DbEnum.Format(school.Kind), DbEnum.Format(school.Status), school.CreatedAt, school.UpdatedAt);
}
