using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Students;
using AzuliaWhiteLabel.Domain.Students;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Students;

/// <summary>Bulk writes with <c>unnest</c> of arrays: one statement per table whatever the number of rows (DES-04).</summary>
internal sealed class StudentImportStore(DbSession session, ITenantContext tenant, ISchoolScope scope) : IStudentImportStore
{
    public async Task<IReadOnlyList<ExistingStudent>> StudentsAsync(CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<ExistingStudent>(new CommandDefinition(
            "select id, full_name, birth_date, is_active from students where tenant_id = @TenantId and school_id = @SchoolId;",
            new { tenant.TenantId, scope.SchoolId }, session.Transaction, cancellationToken: ct))).ToList();

    public async Task<IReadOnlyList<ImportClass>> ClassesAsync(CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<ImportClass>(new CommandDefinition("""
            select cg.id, cg.name, cg.level_id, cg.capacity,
                   (select count(*)::int from enrollments e where e.tenant_id = cg.tenant_id and e.class_group_id = cg.id and e.status = 'active') as enrolled,
                   cg.holding_kind
            from class_groups cg where cg.tenant_id = @TenantId and cg.school_id = @SchoolId and cg.is_active;
            """, new { tenant.TenantId, scope.SchoolId }, session.Transaction, cancellationToken: ct))).ToList();

    public async Task InsertAsync(IReadOnlyList<Student> students, IReadOnlyList<Enrollment> enrollments, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        var rows = students.Select(StudentRepository.StudentRow.FromDomain).ToList();
        await connection.ExecuteAsync(new CommandDefinition("""
            insert into students (id, tenant_id, school_id, full_name, birth_date, gender, level_id, guardian_name, guardian_phone,
                                  guardian_email, special_attention, is_active, created_at, updated_at)
            select u.id, @TenantId, @SchoolId, u.full_name, u.birth_date, u.gender, u.level_id, u.guardian_name, u.guardian_phone,
                   u.guardian_email, u.special_attention, true, @Now, @Now
            from unnest(@Ids, @Names, @BirthDates, @Genders, @LevelIds, @GuardianNames, @Phones, @Emails, @Special)
                 as u(id, full_name, birth_date, gender, level_id, guardian_name, guardian_phone, guardian_email, special_attention);
            """, new
            {
                tenant.TenantId, scope.SchoolId, Now = rows[0].CreatedAt,
                Ids = rows.Select(r => r.Id).ToArray(), Names = rows.Select(r => r.FullName).ToArray(),
                BirthDates = rows.Select(r => r.BirthDate).ToArray(), Genders = rows.Select(r => r.Gender).ToArray(),
                LevelIds = rows.Select(r => r.LevelId).ToArray(), GuardianNames = rows.Select(r => r.GuardianName).ToArray(),
                Phones = rows.Select(r => r.GuardianPhone).ToArray(), Emails = rows.Select(r => r.GuardianEmail).ToArray(),
                Special = rows.Select(r => r.SpecialAttention).ToArray()
            }, session.Transaction, cancellationToken: ct));

        await connection.ExecuteAsync(new CommandDefinition("""
            insert into enrollments (id, tenant_id, school_id, student_id, class_group_id, status, started_at)
            select u.id, @TenantId, @SchoolId, u.student_id, u.class_group_id, 'active', @Now
            from unnest(@Ids, @StudentIds, @ClassIds) as u(id, student_id, class_group_id);
            """, new
            {
                tenant.TenantId, scope.SchoolId, Now = rows[0].CreatedAt,
                Ids = enrollments.Select(e => e.Id).ToArray(), StudentIds = enrollments.Select(e => e.StudentId).ToArray(),
                ClassIds = enrollments.Select(e => e.ClassGroupId).ToArray()
            }, session.Transaction, cancellationToken: ct));
    }

    public async Task<int> DeactivateAsync(IReadOnlyList<Guid> studentIds, Guid? inactiveClassId, DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            update enrollments set status = 'ended', ended_at = @Now
            where tenant_id = @TenantId and student_id = any(@Ids) and status = 'active';

            insert into enrollments (id, tenant_id, school_id, student_id, class_group_id, status, started_at)
            select gen_random_uuid(), @TenantId, @SchoolId, id, @InactiveClassId, 'active', @Now
            from unnest(@Ids) as id where @InactiveClassId is not null;

            update students set is_active = false, inactive_since = @Now, updated_at = @Now
            where tenant_id = @TenantId and school_id = @SchoolId and id = any(@Ids) and is_active;
            """, new { tenant.TenantId, scope.SchoolId, Ids = studentIds.ToArray(), InactiveClassId = inactiveClassId, Now = now },
            session.Transaction, cancellationToken: ct));
}
