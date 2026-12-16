using System.Text.Json;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Integrations;
using AzuliaWhiteLabel.Domain.Integrations;
using AzuliaWhiteLabel.Domain.Students;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Integrations;

internal sealed class SchoolIntegrationRepository(DbSession session, ITenantContext tenant) : ISchoolIntegrationRepository
{
    private sealed class Row
    {
        public Guid TenantId { get; init; }
        public Guid SchoolId { get; init; }
        public string Vendor { get; init; } = null!;
        public string Status { get; init; } = null!;
        public string? PausedReason { get; init; }
        public bool OverrideLimitOnce { get; init; }
        public bool ReconciliationEnabled { get; init; }
        public int? MaxAge { get; init; }
        public int DeactivationLimitPct { get; init; }
        public string[] Categories { get; init; } = [];
        public DateTimeOffset? CredentialUpdatedAt { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset UpdatedAt { get; init; }
    }

    public async Task<SchoolIntegration?> GetAsync(Guid schoolId, CancellationToken ct)
    {
        var row = await (await session.GetConnectionAsync(ct)).QuerySingleOrDefaultAsync<Row>(new CommandDefinition("""
            select tenant_id, school_id, vendor, status, paused_reason, override_limit_once, reconciliation_enabled, max_age,
                   deactivation_limit_pct, categories, credential_updated_at, created_at, updated_at
            from school_integrations where tenant_id = @TenantId and school_id = @SchoolId;
            """, new { tenant.TenantId, SchoolId = schoolId }, session.Transaction, cancellationToken: ct));
        return row is null ? null : SchoolIntegration.Restore(row.TenantId, row.SchoolId, DbEnum.Parse<IntegrationVendor>(row.Vendor),
            DbEnum.Parse<IntegrationStatus>(row.Status), row.PausedReason, row.OverrideLimitOnce, row.ReconciliationEnabled,
            row.MaxAge, row.DeactivationLimitPct, row.Categories, row.CredentialUpdatedAt, row.CreatedAt, row.UpdatedAt);
    }

    public async Task SaveAsync(SchoolIntegration i, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into school_integrations (tenant_id, school_id, vendor, status, paused_reason, override_limit_once,
                reconciliation_enabled, max_age, deactivation_limit_pct, categories, credential_updated_at, created_at, updated_at)
            values (@TenantId, @SchoolId, @Vendor, @Status, @PausedReason, @OverrideLimitOnce, @ReconciliationEnabled, @MaxAge,
                @DeactivationLimitPct, @Categories, null, @CreatedAt, @UpdatedAt)
            on conflict (tenant_id, school_id) do update set
                vendor = excluded.vendor, status = excluded.status, paused_reason = excluded.paused_reason,
                override_limit_once = excluded.override_limit_once, reconciliation_enabled = excluded.reconciliation_enabled,
                max_age = excluded.max_age, deactivation_limit_pct = excluded.deactivation_limit_pct,
                categories = excluded.categories, updated_at = excluded.updated_at,
                credential = case when @CredentialUpdatedAt is null then null else school_integrations.credential end,
                credential_public = case when @CredentialUpdatedAt is null then '{}' else school_integrations.credential_public end,
                credential_updated_at = case when @CredentialUpdatedAt is null then null else school_integrations.credential_updated_at end;
            """, new
            {
                tenant.TenantId, i.SchoolId, Vendor = DbEnum.Format(i.Vendor), Status = DbEnum.Format(i.Status), i.PausedReason,
                i.OverrideLimitOnce, i.ReconciliationEnabled, i.MaxAge, i.DeactivationLimitPct, Categories = i.Categories.ToArray(),
                i.CredentialUpdatedAt, i.CreatedAt, i.UpdatedAt
            }, session.Transaction, cancellationToken: ct));

    public async Task DeleteAsync(Guid schoolId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
            "delete from school_integrations where tenant_id = @TenantId and school_id = @SchoolId;",
            new { tenant.TenantId, SchoolId = schoolId }, session.Transaction, cancellationToken: ct));

    public async Task SaveCredentialAsync(Guid schoolId, byte[] protectedData, IReadOnlyDictionary<string, string> publicFields,
        CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            update school_integrations
            set credential = @Credential, credential_public = cast(@Public as jsonb), credential_updated_at = now()
            where tenant_id = @TenantId and school_id = @SchoolId;
            """, new { tenant.TenantId, SchoolId = schoolId, Credential = protectedData, Public = JsonSerializer.Serialize(publicFields) },
            session.Transaction, cancellationToken: ct));

    public async Task<byte[]?> GetCredentialAsync(Guid schoolId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).QuerySingleOrDefaultAsync<byte[]?>(new CommandDefinition(
            "select credential from school_integrations where tenant_id = @TenantId and school_id = @SchoolId;",
            new { tenant.TenantId, SchoolId = schoolId }, session.Transaction, cancellationToken: ct));

    public async Task<IReadOnlyDictionary<string, string>> GetPublicFieldsAsync(Guid schoolId, CancellationToken ct)
    {
        var json = await (await session.GetConnectionAsync(ct)).QuerySingleOrDefaultAsync<string?>(new CommandDefinition(
            "select credential_public::text from school_integrations where tenant_id = @TenantId and school_id = @SchoolId;",
            new { tenant.TenantId, SchoolId = schoolId }, session.Transaction, cancellationToken: ct));
        return json is null ? new Dictionary<string, string>() : JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];
    }

    public async Task<bool> HasLinksAsync(Guid schoolId, IntegrationVendor vendor, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<bool>(new CommandDefinition("""
            select exists (select 1 from integration_student_links
                           where tenant_id = @TenantId and school_id = @SchoolId and vendor = @Vendor);
            """, new { tenant.TenantId, SchoolId = schoolId, Vendor = DbEnum.Format(vendor) }, session.Transaction, cancellationToken: ct));
}

/// <summary>Bulk writes with <c>unnest</c>, like the spreadsheet import (DES-04): one statement per table.</summary>
internal sealed class ReconciliationStore(DbSession session, ITenantContext tenant) : IReconciliationStore
{
    public async Task<IReadOnlyList<LocalStudent>> StudentsAsync(Guid schoolId, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<LocalStudent>(new CommandDefinition(
            "select id, external_id, full_name as name, is_active as active from students where tenant_id = @TenantId and school_id = @SchoolId;",
            new { tenant.TenantId, SchoolId = schoolId }, session.Transaction, cancellationToken: ct))).ToList();

    public async Task<IReadOnlyDictionary<string, Guid>> LinksAsync(Guid schoolId, IntegrationVendor vendor, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<(string ExternalPersonId, Guid StudentId)>(new CommandDefinition("""
            select external_person_id, student_id from integration_student_links
            where tenant_id = @TenantId and school_id = @SchoolId and vendor = @Vendor;
            """, new { tenant.TenantId, SchoolId = schoolId, Vendor = DbEnum.Format(vendor) }, session.Transaction, cancellationToken: ct)))
            .GroupBy(l => ReconciliationPlanner.NormalizeExternal(l.ExternalPersonId))
            .ToDictionary(g => g.Key, g => g.First().StudentId);

    public async Task<Guid?> HoldingClassAsync(Guid schoolId, string holdingKind, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            select id from class_groups
            where tenant_id = @TenantId and school_id = @SchoolId and holding_kind = @Kind and is_active limit 1;
            """, new { tenant.TenantId, SchoolId = schoolId, Kind = holdingKind }, session.Transaction, cancellationToken: ct));

    public async Task CreateAsync(Guid schoolId, IntegrationVendor vendor, IReadOnlyList<(Student Student, string ExternalPersonId)> students,
        Guid waitingClassId, DateTimeOffset now, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        var rows = students.Select(s => Persistence.Students.StudentRepository.StudentRow.FromDomain(s.Student)).ToList();
        await connection.ExecuteAsync(new CommandDefinition("""
            insert into students (id, tenant_id, school_id, full_name, birth_date, gender, level_id, guardian_name, guardian_phone,
                                  guardian_email, special_attention, external_id, is_active, created_at, updated_at)
            select u.id, @TenantId, @SchoolId, u.full_name, u.birth_date, u.gender, null, u.guardian_name, u.guardian_phone,
                   u.guardian_email, false, u.external_id, true, @Now, @Now
            from unnest(@Ids, @Names, @BirthDates, @Genders, @GuardianNames, @Phones, @Emails, @ExternalIds)
                 as u(id, full_name, birth_date, gender, guardian_name, guardian_phone, guardian_email, external_id);

            insert into enrollments (id, tenant_id, school_id, student_id, class_group_id, status, started_at)
            select gen_random_uuid(), @TenantId, @SchoolId, u.id, @WaitingClassId, 'active', @Now from unnest(@Ids) as u(id);

            insert into integration_student_links (tenant_id, school_id, vendor, external_person_id, student_id, created_at)
            select @TenantId, @SchoolId, @Vendor, u.external_id, u.id, @Now from unnest(@Ids, @ExternalIds) as u(id, external_id)
            on conflict do nothing;
            """, new
            {
                tenant.TenantId, SchoolId = schoolId, Now = now, WaitingClassId = waitingClassId, Vendor = DbEnum.Format(vendor),
                Ids = rows.Select(r => r.Id).ToArray(), Names = rows.Select(r => r.FullName).ToArray(),
                BirthDates = rows.Select(r => r.BirthDate).ToArray(), Genders = rows.Select(r => r.Gender).ToArray(),
                GuardianNames = rows.Select(r => r.GuardianName).ToArray(), Phones = rows.Select(r => r.GuardianPhone).ToArray(),
                Emails = rows.Select(r => r.GuardianEmail).ToArray(), ExternalIds = students.Select(s => s.ExternalPersonId).ToArray()
            }, session.Transaction, cancellationToken: ct));
    }

    public async Task LinkAsync(Guid schoolId, IntegrationVendor vendor, IReadOnlyList<LinkToCreate> links, DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into integration_student_links (tenant_id, school_id, vendor, external_person_id, student_id, created_at)
            select @TenantId, @SchoolId, @Vendor, u.external_id, u.student_id, @Now
            from unnest(@ExternalIds, @StudentIds) as u(external_id, student_id)
            where exists (select 1 from students s where s.tenant_id = @TenantId and s.school_id = @SchoolId and s.id = u.student_id)
            on conflict do nothing;
            """, new
            {
                tenant.TenantId, SchoolId = schoolId, Vendor = DbEnum.Format(vendor), Now = now,
                ExternalIds = links.Select(l => l.ExternalPersonId).ToArray(), StudentIds = links.Select(l => l.StudentId).ToArray()
            }, session.Transaction, cancellationToken: ct));

    public async Task<int> DeactivateAsync(Guid schoolId, IReadOnlyList<Guid> studentIds, Guid? inactiveClassId, DateTimeOffset now,
        CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            update enrollments set status = 'ended', ended_at = @Now
            where tenant_id = @TenantId and school_id = @SchoolId and student_id = any(@Ids) and status = 'active';

            insert into enrollments (id, tenant_id, school_id, student_id, class_group_id, status, started_at)
            select gen_random_uuid(), @TenantId, @SchoolId, id, @InactiveClassId, 'active', @Now
            from unnest(@Ids) as id where @InactiveClassId is not null;

            update students set is_active = false, inactive_since = @Now, updated_at = @Now
            where tenant_id = @TenantId and school_id = @SchoolId and id = any(@Ids) and is_active;
            """, new { tenant.TenantId, SchoolId = schoolId, Ids = studentIds.ToArray(), InactiveClassId = inactiveClassId, Now = now },
            session.Transaction, cancellationToken: ct));

    public async Task AddRunAsync(IntegrationRun r, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into integration_runs (id, tenant_id, school_id, vendor, trigger, status, listed, created, deactivated, linked,
                                          unchanged, ignored, message, started_at, finished_at)
            values (@Id, @TenantId, @SchoolId, @Vendor, @Trigger, @Status, @Listed, @Created, @Deactivated, @Linked,
                    @Unchanged, @Ignored, left(@Message, 1000), @StartedAt, @FinishedAt);
            """, new
            {
                r.Id, tenant.TenantId, r.SchoolId, Vendor = DbEnum.Format(r.Vendor), r.Trigger, r.Status, r.Listed, r.Created,
                r.Deactivated, r.Linked, r.Unchanged, r.Ignored, r.Message, r.StartedAt, r.FinishedAt
            }, session.Transaction, cancellationToken: ct));

    public async Task<IReadOnlyList<IntegrationRun>> RecentRunsAsync(Guid schoolId, int limit, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<RunRow>(new CommandDefinition("""
            select id, school_id, vendor, trigger, status, listed, created, deactivated, linked, unchanged, ignored, message,
                   started_at, finished_at
            from integration_runs where tenant_id = @TenantId and school_id = @SchoolId
            order by started_at desc limit @Limit;
            """, new { tenant.TenantId, SchoolId = schoolId, Limit = limit }, session.Transaction, cancellationToken: ct)))
            .Select(r => new IntegrationRun(r.Id, r.SchoolId, DbEnum.Parse<IntegrationVendor>(r.Vendor), r.Trigger, r.Status, r.Listed,
                r.Created, r.Deactivated, r.Linked, r.Unchanged, r.Ignored, r.Message, r.StartedAt, r.FinishedAt))
            .ToList();

    private sealed class RunRow
    {
        public Guid Id { get; init; }
        public Guid SchoolId { get; init; }
        public string Vendor { get; init; } = null!;
        public string Trigger { get; init; } = null!;
        public string Status { get; init; } = null!;
        public int Listed { get; init; }
        public int Created { get; init; }
        public int Deactivated { get; init; }
        public int Linked { get; init; }
        public int Unchanged { get; init; }
        public int Ignored { get; init; }
        public string? Message { get; init; }
        public DateTimeOffset StartedAt { get; init; }
        public DateTimeOffset FinishedAt { get; init; }
    }
}

/// <summary>Cross-tenant on purpose: the daily job looks at every school, then runs each one inside its own tenant.</summary>
internal sealed class ReconciliationSchedule(DbSession session) : IReconciliationSchedule
{
    public async Task<IReadOnlyList<(Guid TenantId, Guid SchoolId)>> DueAsync(CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<(Guid, Guid)>(new CommandDefinition("""
            select i.tenant_id, i.school_id
            from school_integrations i
            join schools s on s.tenant_id = i.tenant_id and s.id = i.school_id
            join tenants t on t.id = i.tenant_id
            where i.reconciliation_enabled and i.status = 'active' and i.credential is not null
              and s.status = 'active' and t.status = 'active'
            order by i.tenant_id, i.school_id;
            """, transaction: session.Transaction, cancellationToken: ct))).ToList();
}
