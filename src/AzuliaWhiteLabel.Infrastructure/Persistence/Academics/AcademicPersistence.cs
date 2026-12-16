using System.Text.Json;
using AzuliaWhiteLabel.Application.Academics;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Academics;
using AzuliaWhiteLabel.Domain.Common;
using Dapper;
using Npgsql;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Academics;

internal sealed class AudienceRepository(DbSession session, ITenantContext tenant) : IAudienceRepository
{
    public async Task<Audience?> GetAsync(Guid id, CancellationToken ct)
    {
        var row = await (await session.GetConnectionAsync(ct)).QuerySingleOrDefaultAsync<AudienceRow>(new CommandDefinition(
            "select id, tenant_id, name, order_index, created_at, updated_at from audiences where tenant_id = @TenantId and id = @Id;",
            new { tenant.TenantId, Id = id }, session.Transaction, cancellationToken: ct));
        return row is null ? null : Audience.Restore(row.Id, row.TenantId, row.Name, row.OrderIndex, row.CreatedAt, row.UpdatedAt);
    }

    public async Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<bool>(new CommandDefinition(
            "select exists (select 1 from audiences where tenant_id = @TenantId and lower(name) = lower(@Name) and id is distinct from @ExceptId);",
            new { tenant.TenantId, Name = name.Trim(), ExceptId = exceptId }, session.Transaction, cancellationToken: ct));

    public async Task<int> NextOrderAsync(CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<int>(new CommandDefinition(
            "select coalesce(max(order_index), 0) + 1 from audiences where tenant_id = @TenantId;",
            new { tenant.TenantId }, session.Transaction, cancellationToken: ct));

    public async Task<bool> IsInUseAsync(Guid id, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<bool>(new CommandDefinition("""
            select exists (select 1 from levels where tenant_id = @TenantId and audience_id = @Id)
                or exists (select 1 from class_groups where tenant_id = @TenantId and audience_id = @Id);
            """, new { tenant.TenantId, Id = id }, session.Transaction, cancellationToken: ct));

    public async Task AddAsync(Audience audience, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into audiences (id, tenant_id, name, order_index, created_at, updated_at)
            values (@Id, @TenantId, @Name, @Order, @CreatedAt, @UpdatedAt);
            """, audience, session.Transaction, cancellationToken: ct));

    public async Task UpdateAsync(Audience audience, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
            "update audiences set name = @Name, order_index = @Order, updated_at = @UpdatedAt where tenant_id = @TenantId and id = @Id;",
            audience, session.Transaction, cancellationToken: ct));

    public async Task DeleteAsync(Guid id, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
            "delete from audiences where tenant_id = @TenantId and id = @Id;",
            new { tenant.TenantId, Id = id }, session.Transaction, cancellationToken: ct));

    private sealed record AudienceRow(Guid Id, Guid TenantId, string Name, int OrderIndex, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
}

internal sealed class LevelRepository(DbSession session, ITenantContext tenant) : ILevelRepository
{
    public async Task<Level?> GetAsync(Guid id, CancellationToken ct) => (await LoadAsync(id, ct)).SingleOrDefault();

    public Task<IReadOnlyList<Level>> ListAsync(CancellationToken ct) => LoadAsync(null, ct);

    public async Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<bool>(new CommandDefinition(
            "select exists (select 1 from levels where tenant_id = @TenantId and lower(name) = lower(@Name) and id is distinct from @ExceptId);",
            new { tenant.TenantId, Name = name.Trim(), ExceptId = exceptId }, session.Transaction, cancellationToken: ct));

    public async Task AddAsync(Level level, CancellationToken ct)
    {
        await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into levels (id, tenant_id, name, audience_id, order_index, is_active, created_at, updated_at)
            values (@Id, @TenantId, @Name, @AudienceId, @Order, @IsActive, @CreatedAt, @UpdatedAt);
            """, level, session.Transaction, cancellationToken: ct));
        await SaveCompetenciesAsync(level, ct);
    }

    public async Task UpdateAsync(Level level, CancellationToken ct)
    {
        await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            update levels set name = @Name, audience_id = @AudienceId, order_index = @Order, is_active = @IsActive,
                              updated_at = @UpdatedAt
            where tenant_id = @TenantId and id = @Id;
            """, level, session.Transaction, cancellationToken: ct));
        await SaveCompetenciesAsync(level, ct);
    }

    // Kept ids are updated, new ones inserted, missing ones deleted (evaluations keep their own copy of the name).
    private async Task SaveCompetenciesAsync(Level level, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        var ids = level.Competencies.Select(c => c.Id).ToArray();
        await connection.ExecuteAsync(new CommandDefinition(
            "delete from competencies where tenant_id = @TenantId and level_id = @LevelId and not (id = any(@Ids));",
            new { level.TenantId, LevelId = level.Id, Ids = ids }, session.Transaction, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition("""
            insert into competencies (id, tenant_id, level_id, name, category, order_index)
            values (@Id, @TenantId, @LevelId, @Name, @Category, @Order)
            on conflict (id) do update set name = excluded.name, category = excluded.category, order_index = excluded.order_index;
            """, level.Competencies.Select((c, i) => new { c.Id, level.TenantId, LevelId = level.Id, c.Name, c.Category, Order = i + 1 }),
            session.Transaction, cancellationToken: ct));
    }

    private async Task<IReadOnlyList<Level>> LoadAsync(Guid? id, CancellationToken ct)
    {
        const string sql = """
            select id, tenant_id, name, audience_id, order_index, is_active, created_at, updated_at
            from levels where tenant_id = @TenantId and (cast(@Id as uuid) is null or id = @Id) order by order_index;

            select id, level_id, name, category from competencies
            where tenant_id = @TenantId and (cast(@Id as uuid) is null or level_id = @Id) order by order_index;
            """;
        await using var grid = await (await session.GetConnectionAsync(ct)).QueryMultipleAsync(new CommandDefinition(
            sql, new { tenant.TenantId, Id = id }, session.Transaction, cancellationToken: ct));
        var levels = (await grid.ReadAsync<LevelRow>()).ToList();
        var competencies = (await grid.ReadAsync<CompetencyRow>()).ToLookup(c => c.LevelId);
        return levels.Select(l => Level.Restore(l.Id, l.TenantId, l.Name, l.AudienceId, l.OrderIndex, l.IsActive, l.CreatedAt,
            l.UpdatedAt, competencies[l.Id].Select(c => new Competency(c.Id, c.Name, c.Category)))).ToList();
    }

    private sealed record LevelRow(Guid Id, Guid TenantId, string Name, Guid? AudienceId, int OrderIndex, bool IsActive,
        DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

    private sealed record CompetencyRow(Guid Id, Guid LevelId, string Name, string? Category);
}

internal sealed class EvaluationPeriodRepository(DbSession session, ITenantContext tenant)
    : IEvaluationPeriodRepository, IEvaluationPeriodMaintenance
{
    private const string Select = """
        select id, tenant_id, school_id, name, start_date, end_date, is_active, closed_at, created_at from evaluation_periods
        """;

    public Task<EvaluationPeriod?> GetAsync(Guid id, CancellationToken ct)
        => LoadAsync($"{Select} where tenant_id = @TenantId and id = @Id;", new { tenant.TenantId, Id = id }, ct);

    public Task<EvaluationPeriod?> GetActiveAsync(Guid schoolId, CancellationToken ct)
        => LoadAsync($"{Select} where tenant_id = @TenantId and school_id = @SchoolId and is_active;",
            new { tenant.TenantId, SchoolId = schoolId }, ct);

    public async Task<Result> AddAsync(EvaluationPeriod period, CancellationToken ct)
    {
        try
        {
            // Savepoint: a unique violation must not abort the request transaction.
            await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
                savepoint period_insert;
                insert into evaluation_periods (id, tenant_id, school_id, name, start_date, end_date, is_active, closed_at, created_at)
                values (@Id, @TenantId, @SchoolId, @Name, @StartDate, @EndDate, @IsActive, @ClosedAt, @CreatedAt);
                release savepoint period_insert;
                """, period, session.Transaction, cancellationToken: ct));
            return Result.Success();
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
                "rollback to savepoint period_insert;", transaction: session.Transaction, cancellationToken: ct));
            return Result.Failure(EvaluationPeriodErrors.ConcurrentChange);
        }
    }

    public async Task UpdateAsync(EvaluationPeriod period, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
            "update evaluation_periods set is_active = @IsActive, closed_at = @ClosedAt where tenant_id = @TenantId and id = @Id;",
            period, session.Transaction, cancellationToken: ct));

    // Platform job across tenants: the only statement here without a tenant filter, on purpose.
    public async Task<int> CloseExpiredAsync(DateOnly today, DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
            "update evaluation_periods set is_active = false, closed_at = @Now where is_active and end_date < @Today;",
            new { Today = today, Now = now }, session.Transaction, cancellationToken: ct));

    private async Task<EvaluationPeriod?> LoadAsync(string sql, object parameters, CancellationToken ct)
    {
        var row = await (await session.GetConnectionAsync(ct)).QuerySingleOrDefaultAsync<PeriodRow>(
            new CommandDefinition(sql, parameters, session.Transaction, cancellationToken: ct));
        return row is null ? null : EvaluationPeriod.Restore(row.Id, row.TenantId, row.SchoolId, row.Name, row.StartDate,
            row.EndDate, row.IsActive, row.ClosedAt, row.CreatedAt);
    }

    private sealed record PeriodRow(Guid Id, Guid TenantId, Guid SchoolId, string Name, DateOnly StartDate, DateOnly EndDate,
        bool IsActive, DateTimeOffset? ClosedAt, DateTimeOffset CreatedAt);
}

internal sealed class SchoolSettingsRepository(DbSession session, ITenantContext tenant, TimeProvider clock)
    : ISchoolSettingsRepository
{
    public async Task<SchoolSettings> GetAsync(Guid schoolId, CancellationToken ct)
    {
        var row = await (await session.GetConnectionAsync(ct)).QuerySingleOrDefaultAsync<SettingsRow>(new CommandDefinition("""
            select teacher_can_approve_evaluations, notification_preferences::text as notification_preferences, updated_at, renewal_warning_days
            from school_settings where tenant_id = @TenantId and school_id = @SchoolId;
            """, new { tenant.TenantId, SchoolId = schoolId }, session.Transaction, cancellationToken: ct));
        return row is null
            ? SchoolSettings.Default(tenant.TenantId, schoolId, clock.GetUtcNow())
            : SchoolSettings.Restore(tenant.TenantId, schoolId, row.TeacherCanApproveEvaluations,
                JsonSerializer.Deserialize<Dictionary<string, bool>>(row.NotificationPreferences)!, row.UpdatedAt, row.RenewalWarningDays);
    }

    public async Task SaveAsync(SchoolSettings settings, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into school_settings (tenant_id, school_id, teacher_can_approve_evaluations, notification_preferences, updated_at,
                                         renewal_warning_days)
            values (@TenantId, @SchoolId, @TeacherCanApproveEvaluations, cast(@Notifications as jsonb), @UpdatedAt, @RenewalWarningDays)
            on conflict (tenant_id, school_id) do update set
                teacher_can_approve_evaluations = excluded.teacher_can_approve_evaluations,
                renewal_warning_days = excluded.renewal_warning_days,
                notification_preferences = excluded.notification_preferences, updated_at = excluded.updated_at;
            """, new
            {
                settings.TenantId, settings.SchoolId, settings.TeacherCanApproveEvaluations,
                Notifications = JsonSerializer.Serialize(settings.Notifications), settings.UpdatedAt, settings.RenewalWarningDays
            }, session.Transaction, cancellationToken: ct));

    private sealed record SettingsRow(bool TeacherCanApproveEvaluations, string NotificationPreferences, DateTimeOffset UpdatedAt, int RenewalWarningDays);
}

internal sealed class AcademicQueries(DbSession session, ITenantContext tenant) : IAcademicQueries
{
    public async Task<IReadOnlyList<AudienceDto>> ListAudiencesAsync(CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<AudienceDto>(new CommandDefinition(
            "select id, name, order_index as \"order\" from audiences where tenant_id = @TenantId order by order_index, lower(name);",
            new { tenant.TenantId }, session.Transaction, cancellationToken: ct))).ToList();

    public async Task<IReadOnlyList<LevelDto>> ListLevelsAsync(bool includeInactive, CancellationToken ct)
    {
        const string sql = """
            select id, name, audience_id, order_index, is_active from levels
            where tenant_id = @TenantId and (@IncludeInactive or is_active) order by order_index;
            select id, level_id, name, category from competencies where tenant_id = @TenantId order by order_index;
            """;
        await using var grid = await (await session.GetConnectionAsync(ct)).QueryMultipleAsync(new CommandDefinition(
            sql, new { tenant.TenantId, IncludeInactive = includeInactive }, session.Transaction, cancellationToken: ct));
        var levels = (await grid.ReadAsync<LevelRow>()).ToList();
        var competencies = (await grid.ReadAsync<CompetencyRow>()).ToLookup(c => c.LevelId);
        return levels.Select(l => new LevelDto(l.Id, l.Name, l.AudienceId, l.OrderIndex, l.IsActive,
            competencies[l.Id].Select(c => new CompetencyDto(c.Id, c.Name, c.Category)).ToList())).ToList();
    }

    public async Task<IReadOnlyList<EvaluationPeriodDto>> ListPeriodsAsync(Guid schoolId, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<EvaluationPeriodDto>(new CommandDefinition("""
            select id, name, start_date, end_date, is_active, closed_at from evaluation_periods
            where tenant_id = @TenantId and school_id = @SchoolId order by is_active desc, start_date desc;
            """, new { tenant.TenantId, SchoolId = schoolId }, session.Transaction, cancellationToken: ct))).ToList();

    private sealed record LevelRow(Guid Id, string Name, Guid? AudienceId, int OrderIndex, bool IsActive);

    private sealed record CompetencyRow(Guid Id, Guid LevelId, string Name, string? Category);
}
