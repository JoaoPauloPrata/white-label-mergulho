using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Invitations;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Invitations;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Invitations;

internal sealed class InvitationRepository(DbSession session, ITenantContext tenant) : IInvitationRepository
{
    private const string SelectInvitation = """
        select id, tenant_id, email, full_name, role, code_hash, status, expires_at, invited_by, completed_user_id,
               created_at, updated_at
        from invitations
        """;

    public Task<Invitation?> GetAsync(Guid id, CancellationToken ct)
        => LoadAsync($"{SelectInvitation} where tenant_id = @TenantId and id = @Id;", new { tenant.TenantId, Id = id }, ct);

    public Task<Invitation?> GetPendingByEmailAsync(EmailAddress email, CancellationToken ct)
        => LoadAsync($"{SelectInvitation} where tenant_id = @TenantId and email = @Email and status = 'pending';",
            new { tenant.TenantId, Email = email.Value }, ct);

    public async Task AddAsync(Invitation invitation, CancellationToken ct)
    {
        const string sql = """
            insert into invitations (id, tenant_id, email, full_name, role, code_hash, status, expires_at, invited_by,
                                     completed_user_id, created_at, updated_at)
            values (@Id, @TenantId, @Email, @FullName, @Role, @CodeHash, @Status, @ExpiresAt, @InvitedBy,
                    @CompletedUserId, @CreatedAt, @UpdatedAt);
            """;
        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(sql, Row(invitation), session.Transaction, cancellationToken: ct));
        await SaveSchoolsAsync(invitation, ct);
    }

    public async Task UpdateAsync(Invitation invitation, CancellationToken ct)
    {
        const string sql = """
            update invitations
            set full_name = @FullName, role = @Role, code_hash = @CodeHash, status = @Status, expires_at = @ExpiresAt,
                completed_user_id = @CompletedUserId, updated_at = @UpdatedAt
            where tenant_id = @TenantId and id = @Id;
            """;
        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(sql, Row(invitation), session.Transaction, cancellationToken: ct));
        await SaveSchoolsAsync(invitation, ct);
    }

    private async Task SaveSchoolsAsync(Invitation invitation, CancellationToken ct)
    {
        const string sql = """
            delete from invitation_schools where tenant_id = @TenantId and invitation_id = @Id;
            insert into invitation_schools (tenant_id, invitation_id, school_id)
            select @TenantId, @Id, unnest(@SchoolIds);
            """;
        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(sql,
            new { invitation.TenantId, invitation.Id, SchoolIds = invitation.SchoolIds.ToArray() },
            session.Transaction, cancellationToken: ct));
    }

    private async Task<Invitation?> LoadAsync(string sql, object parameters, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<InvitationRow>(
            new CommandDefinition(sql, parameters, session.Transaction, cancellationToken: ct));
        if (row is null) return null;

        var schools = await connection.QueryAsync<Guid>(new CommandDefinition(
            "select school_id from invitation_schools where tenant_id = @TenantId and invitation_id = @Id;",
            new { tenant.TenantId, row.Id }, session.Transaction, cancellationToken: ct));

        return Invitation.Restore(row.Id, row.TenantId, EmailAddress.Restore(row.Email), row.FullName,
            DbEnum.Parse<SchoolRole>(row.Role), row.CodeHash, DbEnum.Parse<InvitationStatus>(row.Status), row.ExpiresAt,
            row.InvitedBy, row.CompletedUserId, row.CreatedAt, row.UpdatedAt, schools);
    }

    private static object Row(Invitation i) => new
    {
        i.Id, i.TenantId, Email = i.Email.Value, i.FullName, Role = DbEnum.Format(i.Role), i.CodeHash,
        Status = DbEnum.Format(i.Status), i.ExpiresAt, i.InvitedBy, i.CompletedUserId, i.CreatedAt, i.UpdatedAt
    };

    private sealed record InvitationRow(
        Guid Id, Guid TenantId, string Email, string FullName, string Role, string CodeHash, string Status,
        DateTimeOffset ExpiresAt, Guid InvitedBy, Guid? CompletedUserId, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
}

internal sealed class PasswordResetRepository(DbSession session, ITenantContext tenant) : IPasswordResetRepository
{
    public async Task<IReadOnlyList<PasswordResetCode>> GetOpenAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        const string sql = """
            select id, tenant_id, user_id, code_hash, expires_at, used_at, created_by, created_at
            from password_reset_codes
            where tenant_id = @TenantId and user_id = @UserId and used_at is null and expires_at > @Now
            order by created_at desc
            limit 5;
            """;
        var connection = await session.GetConnectionAsync(ct);
        var rows = await connection.QueryAsync<ResetRow>(new CommandDefinition(
            sql, new { tenant.TenantId, UserId = userId, Now = now }, session.Transaction, cancellationToken: ct));
        return rows.Select(r => PasswordResetCode.Restore(r.Id, r.TenantId, r.UserId, r.CodeHash, r.ExpiresAt, r.UsedAt,
            r.CreatedBy, r.CreatedAt)).ToList();
    }

    public async Task AddAsync(PasswordResetCode code, CancellationToken ct)
    {
        const string sql = """
            insert into password_reset_codes (id, tenant_id, user_id, code_hash, expires_at, used_at, created_by, created_at)
            values (@Id, @TenantId, @UserId, @CodeHash, @ExpiresAt, @UsedAt, @CreatedBy, @CreatedAt);
            """;
        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(sql, code, session.Transaction, cancellationToken: ct));
    }

    public async Task UpdateAsync(PasswordResetCode code, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "update password_reset_codes set used_at = @UsedAt where tenant_id = @TenantId and id = @Id;",
            new { code.UsedAt, tenant.TenantId, code.Id }, session.Transaction, cancellationToken: ct));
    }

    private sealed record ResetRow(
        Guid Id, Guid TenantId, Guid UserId, string CodeHash, DateTimeOffset ExpiresAt, DateTimeOffset? UsedAt,
        Guid CreatedBy, DateTimeOffset CreatedAt);
}

internal sealed class InvitationQueries(DbSession session, ITenantContext tenant, TimeProvider clock) : IInvitationQueries
{
    public async Task<IReadOnlyList<InvitationDto>> ListPendingAsync(IReadOnlyCollection<Guid> schoolIds, CancellationToken ct)
    {
        const string sql = """
            select i.id, i.email, i.full_name, i.role, i.expires_at,
                   array_agg(s.id order by s.name) as school_ids, array_agg(s.name order by s.name) as school_names
            from invitations i
            join invitation_schools x on x.tenant_id = i.tenant_id and x.invitation_id = i.id
            join schools s on s.tenant_id = x.tenant_id and s.id = x.school_id
            where i.tenant_id = @TenantId and i.status = 'pending'
              and exists (select 1 from invitation_schools y
                          where y.tenant_id = i.tenant_id and y.invitation_id = i.id and y.school_id = any(@SchoolIds))
            group by i.id
            order by i.created_at desc;
            """;
        var connection = await session.GetConnectionAsync(ct);
        var rows = await connection.QueryAsync<ListRow>(new CommandDefinition(
            sql, new { tenant.TenantId, SchoolIds = schoolIds.ToArray() }, session.Transaction, cancellationToken: ct));
        var now = clock.GetUtcNow();
        return rows.Select(r => new InvitationDto(r.Id, r.Email, r.FullName, DbEnum.Camel(r.Role), r.SchoolIds,
            r.SchoolNames, r.ExpiresAt, r.ExpiresAt <= now)).ToList();
    }

    public async Task<IReadOnlyList<string>> SchoolNamesAsync(IReadOnlyCollection<Guid> schoolIds, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        return (await connection.QueryAsync<string>(new CommandDefinition(
            "select name from schools where tenant_id = @TenantId and id = any(@Ids) order by name;",
            new { tenant.TenantId, Ids = schoolIds.ToArray() }, session.Transaction, cancellationToken: ct))).ToList();
    }

    private sealed class ListRow
    {
        public Guid Id { get; init; }
        public string Email { get; init; } = null!;
        public string FullName { get; init; } = null!;
        public string Role { get; init; } = null!;
        public DateTimeOffset ExpiresAt { get; init; }
        public Guid[] SchoolIds { get; init; } = [];
        public string[] SchoolNames { get; init; } = [];
    }
}
