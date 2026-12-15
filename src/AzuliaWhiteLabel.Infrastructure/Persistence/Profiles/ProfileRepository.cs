using AzuliaWhiteLabel.Application.Profiles;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Profiles;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Profiles;

/// <summary>Profiles are per user account (not per tenant): no tenant filter here, see <see cref="IProfileRepository"/>.</summary>
internal sealed class ProfileRepository(DbSession session) : IProfileRepository
{
    public async Task<Profile?> GetAsync(Guid userId, CancellationToken ct)
    {
        const string sql = """
            select user_id, full_name, cpf, phone, birth_date, must_change_password, created_at, updated_at
            from profiles where user_id = @UserId;
            """;

        var connection = await session.GetConnectionAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<ProfileRow>(new CommandDefinition(
            sql, new { UserId = userId }, session.Transaction, cancellationToken: ct));

        return row?.ToDomain();
    }

    public async Task AddAsync(Profile profile, CancellationToken ct)
    {
        const string sql = """
            insert into profiles (user_id, full_name, cpf, phone, birth_date, must_change_password, created_at, updated_at)
            values (@UserId, @FullName, @Cpf, @Phone, @BirthDate, @MustChangePassword, @CreatedAt, @UpdatedAt);
            """;

        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            sql, ProfileRow.FromDomain(profile), session.Transaction, cancellationToken: ct));
    }

    public async Task UpdateAsync(Profile profile, CancellationToken ct)
    {
        const string sql = """
            update profiles
            set full_name = @FullName, cpf = @Cpf, phone = @Phone, birth_date = @BirthDate,
                must_change_password = @MustChangePassword, updated_at = @UpdatedAt
            where user_id = @UserId;
            """;

        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            sql, ProfileRow.FromDomain(profile), session.Transaction, cancellationToken: ct));
    }

    private sealed record ProfileRow(
        Guid UserId, string FullName, string? Cpf, string? Phone, DateOnly? BirthDate, bool MustChangePassword,
        DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
    {
        public Profile ToDomain() => Profile.Restore(
            UserId, FullName,
            Cpf is null ? null : Domain.Common.Cpf.Restore(Cpf),
            Phone is null ? null : PhoneNumber.Restore(Phone),
            BirthDate, MustChangePassword, CreatedAt, UpdatedAt);

        public static ProfileRow FromDomain(Profile p) => new(
            p.UserId, p.FullName, p.Cpf?.Value, p.Phone?.Value, p.BirthDate, p.MustChangePassword,
            p.CreatedAt, p.UpdatedAt);
    }
}
