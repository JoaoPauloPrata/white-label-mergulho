using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Students;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Students;

internal sealed class StudentRetentionStore(DbSession session, ITenantContext tenant) : IStudentRetentionStore
{
    public async Task<int?> GetRetentionDaysAsync(CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<int?>(new CommandDefinition(
            "select inactive_student_retention_days from tenant_settings where tenant_id = @TenantId;",
            new { tenant.TenantId }, session.Transaction, cancellationToken: ct));

    public async Task SaveRetentionDaysAsync(int? days, DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into tenant_settings (tenant_id, inactive_student_retention_days, updated_at) values (@TenantId, @Days, @Now)
            on conflict (tenant_id) do update set inactive_student_retention_days = excluded.inactive_student_retention_days,
                updated_at = excluded.updated_at;
            """, new { tenant.TenantId, Days = days, Now = now }, session.Transaction, cancellationToken: ct));

    // Cascades remove enrollments, attendances, evaluations, level history and notes (foreign keys of the student).
    public async Task<int> PurgeAsync(DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<int>(new CommandDefinition("""
            with doomed as (
                select s.tenant_id, s.school_id, s.id, s.inactive_since
                from students s join tenant_settings ts on ts.tenant_id = s.tenant_id
                where not s.is_active and ts.inactive_student_retention_days is not null
                  and s.inactive_since < @Now - make_interval(days => ts.inactive_student_retention_days)
            ), logged as (
                insert into student_deletions (id, tenant_id, school_id, student_id, inactive_since, deleted_at)
                select gen_random_uuid(), tenant_id, school_id, id, inactive_since, @Now from doomed
            ), deleted as (
                delete from students s using doomed d where s.tenant_id = d.tenant_id and s.id = d.id returning s.id
            )
            select count(*)::int from deleted;
            """, new { Now = now }, session.Transaction, cancellationToken: ct));
}
