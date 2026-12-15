using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Students;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Students;
using AzuliaWhiteLabel.Infrastructure.Persistence.Classes;
using Dapper;
using Npgsql;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Students;

internal sealed class StudentRepository(DbSession session, ITenantContext tenant) : IStudentRepository
{
    public async Task<Student?> GetAsync(Guid id, CancellationToken ct)
    {
        var row = await (await session.GetConnectionAsync(ct)).QuerySingleOrDefaultAsync<StudentRow>(new CommandDefinition("""
            select id, tenant_id, school_id, full_name, birth_date, gender, level_id, guardian_name, guardian_phone, guardian_email,
                   special_attention, external_id, is_active, inactive_since, created_at, updated_at
            from students where tenant_id = @TenantId and id = @Id;
            """, new { tenant.TenantId, Id = id }, session.Transaction, cancellationToken: ct));
        return row?.ToDomain();
    }

    public async Task AddAsync(Student student, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into students (id, tenant_id, school_id, full_name, birth_date, gender, level_id, guardian_name, guardian_phone,
                                  guardian_email, special_attention, external_id, is_active, inactive_since, created_at, updated_at)
            values (@Id, @TenantId, @SchoolId, @FullName, @BirthDate, @Gender, @LevelId, @GuardianName, @GuardianPhone,
                    @GuardianEmail, @SpecialAttention, @ExternalId, @IsActive, @InactiveSince, @CreatedAt, @UpdatedAt);
            """, StudentRow.FromDomain(student), session.Transaction, cancellationToken: ct));

    public async Task UpdateAsync(Student student, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            update students
            set full_name = @FullName, birth_date = @BirthDate, gender = @Gender, level_id = @LevelId,
                guardian_name = @GuardianName, guardian_phone = @GuardianPhone, guardian_email = @GuardianEmail,
                special_attention = @SpecialAttention, external_id = @ExternalId, is_active = @IsActive,
                inactive_since = @InactiveSince, updated_at = @UpdatedAt
            where tenant_id = @TenantId and id = @Id;
            """, StudentRow.FromDomain(student), session.Transaction, cancellationToken: ct));

    internal sealed class StudentRow
    {
        public Guid Id { get; init; }
        public Guid TenantId { get; init; }
        public Guid SchoolId { get; init; }
        public string FullName { get; init; } = null!;
        public DateOnly? BirthDate { get; init; }
        public string? Gender { get; init; }
        public Guid? LevelId { get; init; }
        public string GuardianName { get; init; } = null!;
        public string? GuardianPhone { get; init; }
        public string? GuardianEmail { get; init; }
        public bool SpecialAttention { get; init; }
        public string? ExternalId { get; init; }
        public bool IsActive { get; init; }
        public DateTimeOffset? InactiveSince { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset UpdatedAt { get; init; }

        public Student ToDomain() => Student.Restore(Id, TenantId, SchoolId, FullName, BirthDate,
            Gender is null ? null : DbEnum.Parse<Gender>(Gender), LevelId,
            new Guardian(GuardianName, GuardianPhone is null ? null : PhoneNumber.Restore(GuardianPhone),
                GuardianEmail is null ? null : EmailAddress.Restore(GuardianEmail)),
            SpecialAttention, ExternalId, IsActive, InactiveSince, CreatedAt, UpdatedAt);

        public static StudentRow FromDomain(Student s) => new()
        {
            Id = s.Id, TenantId = s.TenantId, SchoolId = s.SchoolId, FullName = s.FullName, BirthDate = s.BirthDate,
            Gender = s.Gender is { } g ? DbEnum.Format(g) : null, LevelId = s.LevelId, GuardianName = s.Guardian.Name,
            GuardianPhone = s.Guardian.Phone?.Value, GuardianEmail = s.Guardian.Email?.Value,
            SpecialAttention = s.SpecialAttention, ExternalId = s.ExternalId, IsActive = s.IsActive,
            InactiveSince = s.InactiveSince, CreatedAt = s.CreatedAt, UpdatedAt = s.UpdatedAt
        };
    }
}

internal sealed class EnrollmentRepository(DbSession session, ITenantContext tenant) : IEnrollmentRepository
{
    public async Task<IReadOnlyList<Enrollment>> GetActiveAsync(Guid studentId, CancellationToken ct)
    {
        var rows = await (await session.GetConnectionAsync(ct)).QueryAsync<EnrollmentRow>(new CommandDefinition("""
            select id, tenant_id, school_id, student_id, class_group_id, status, started_at, ended_at, renewal_date
            from enrollments where tenant_id = @TenantId and student_id = @StudentId and status = 'active'
            order by started_at;
            """, new { tenant.TenantId, StudentId = studentId }, session.Transaction, cancellationToken: ct));
        return rows.Select(r => Enrollment.Restore(r.Id, r.TenantId, r.SchoolId, r.StudentId, r.ClassGroupId,
            DbEnum.Parse<EnrollmentStatus>(r.Status), r.StartedAt, r.EndedAt, r.RenewalDate)).ToList();
    }

    public async Task<int> CountActiveAsync(Guid classGroupId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<int>(new CommandDefinition(
            "select count(*) from enrollments where tenant_id = @TenantId and class_group_id = @Id and status = 'active';",
            new { tenant.TenantId, Id = classGroupId }, session.Transaction, cancellationToken: ct));

    public async Task<Result> AddAsync(Enrollment enrollment, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                savepoint enrollment_insert;
                insert into enrollments (id, tenant_id, school_id, student_id, class_group_id, status, started_at, ended_at, renewal_date)
                values (@Id, @TenantId, @SchoolId, @StudentId, @ClassGroupId, @Status, @StartedAt, @EndedAt, @RenewalDate);
                release savepoint enrollment_insert;
                """, Row(enrollment), session.Transaction, cancellationToken: ct));
            return Result.Success();
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await connection.ExecuteAsync(new CommandDefinition("rollback to savepoint enrollment_insert;",
                transaction: session.Transaction, cancellationToken: ct));
            return Result.Failure(StudentErrors.AlreadyEnrolled);
        }
    }

    public async Task UpdateAsync(Enrollment enrollment, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            update enrollments set status = @Status, ended_at = @EndedAt, renewal_date = @RenewalDate
            where tenant_id = @TenantId and id = @Id;
            """, Row(enrollment), session.Transaction, cancellationToken: ct));

    private static object Row(Enrollment e) => new
    {
        e.Id, e.TenantId, e.SchoolId, e.StudentId, e.ClassGroupId, Status = DbEnum.Format(e.Status), e.StartedAt, e.EndedAt,
        e.RenewalDate
    };

    private sealed record EnrollmentRow(Guid Id, Guid TenantId, Guid SchoolId, Guid StudentId, Guid ClassGroupId, string Status,
        DateTimeOffset StartedAt, DateTimeOffset? EndedAt, DateOnly? RenewalDate);
}

internal sealed class StudentQueries(DbSession session, ITenantContext tenant, ISchoolScope scope, ICurrentUser user)
    : IStudentQueries
{
    // A student is visible when the role sees every class, or the student is active in a visible class.
    private const string VisibleStudent = $"""
        (@SeesAll or exists (select 1 from enrollments ve join class_groups cg on cg.tenant_id = ve.tenant_id and cg.id = ve.class_group_id
                             where ve.tenant_id = st.tenant_id and ve.student_id = st.id and ve.status = 'active'
                               and {ClassScopeSql.VisibleClass}))
        """;

    public async Task<StudentPageDto> ListAsync(StudentFilter filter, CancellationToken ct)
    {
        var sql = $"""
            select st.id, st.full_name, st.birth_date, st.level_id, l.name as level_name, st.is_active, st.special_attention,
                   count(*) over () as total
            from students st
            left join levels l on l.tenant_id = st.tenant_id and l.id = st.level_id
            where st.tenant_id = @TenantId and st.school_id = @SchoolId and {VisibleStudent}
              and (cast(@Search as text) is null or st.full_name ilike '%' || @Search || '%')
              and (cast(@LevelId as uuid) is null or st.level_id = @LevelId)
              and (not @WithoutLevel or st.level_id is null)
              and (cast(@Status as text) is null or st.is_active = (@Status = 'active'))
              and (cast(@ClassGroupId as uuid) is null or exists (
                    select 1 from enrollments fe where fe.tenant_id = st.tenant_id and fe.student_id = st.id
                      and fe.class_group_id = @ClassGroupId and fe.status = 'active'))
            order by lower(st.full_name)
            limit @PageSize offset @Offset;
            """;
        var parameters = new DynamicParameters(ClassScopeSql.Parameters(tenant, scope, user));
        parameters.AddDynamicParams(new
        {
            Search = string.IsNullOrWhiteSpace(filter.Search) ? null : filter.Search.Trim(),
            filter.LevelId, filter.WithoutLevel, filter.Status, filter.ClassGroupId, filter.PageSize,
            Offset = (filter.Page - 1) * filter.PageSize
        });

        var connection = await session.GetConnectionAsync(ct);
        var rows = (await connection.QueryAsync<ListRow>(new CommandDefinition(sql, parameters, session.Transaction,
            cancellationToken: ct))).ToList();
        var classes = (await connection.QueryAsync<ClassRow>(new CommandDefinition("""
            select e.student_id, cg.id as class_group_id, cg.name, cg.holding_kind,
                   case when e.renewal_date between today.d and today.d + coalesce(ss.renewal_warning_days, 10)
                        then e.renewal_date - today.d end as renewal_in_days
            from enrollments e join class_groups cg on cg.tenant_id = e.tenant_id and cg.id = e.class_group_id
            cross join (select (now() at time zone 'America/Sao_Paulo')::date as d) today
            left join school_settings ss on ss.tenant_id = e.tenant_id and ss.school_id = e.school_id
            where e.tenant_id = @TenantId and e.student_id = any(@Ids) and e.status = 'active'
            order by cg.name;
            """, new { tenant.TenantId, Ids = rows.Select(r => r.Id).ToArray() }, session.Transaction,
            cancellationToken: ct))).ToLookup(c => c.StudentId);

        return new StudentPageDto(rows.Select(r => new StudentListItemDto(r.Id, r.FullName, r.BirthDate, r.LevelId, r.LevelName,
                r.IsActive, r.SpecialAttention, classes[r.Id].Select(c => new StudentClassDto(c.ClassGroupId, c.Name,
                    c.HoldingKind is null ? null : DbEnum.Camel(c.HoldingKind), c.RenewalInDays)).ToList())).ToList(),
            (int)(rows.FirstOrDefault()?.Total ?? 0), filter.Page, filter.PageSize);
    }

    public async Task<StudentProfileDto?> GetProfileAsync(Guid id, bool withPrivateData, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<ProfileRow>(new CommandDefinition("""
            select st.id, st.full_name, st.birth_date, st.gender, st.level_id, l.name as level_name, st.is_active,
                   st.inactive_since, st.special_attention, st.guardian_name, st.guardian_phone, st.guardian_email
            from students st left join levels l on l.tenant_id = st.tenant_id and l.id = st.level_id
            where st.tenant_id = @TenantId and st.school_id = @SchoolId and st.id = @Id;
            """, new { tenant.TenantId, scope.SchoolId, Id = id }, session.Transaction, cancellationToken: ct));
        if (row is null) return null;

        var history = await connection.QueryAsync<HistoryRow>(new CommandDefinition("""
            select e.id, e.class_group_id, cg.name as class_name, cg.holding_kind, e.status = 'active' as is_active,
                   e.started_at, e.ended_at, e.renewal_date
            from enrollments e join class_groups cg on cg.tenant_id = e.tenant_id and cg.id = e.class_group_id
            where e.tenant_id = @TenantId and e.student_id = @Id
            order by e.started_at desc;
            """, new { tenant.TenantId, Id = id }, session.Transaction, cancellationToken: ct));

        return new StudentProfileDto(row.Id, row.FullName, row.BirthDate, row.Gender, row.LevelId, row.LevelName, row.IsActive,
            row.InactiveSince, row.SpecialAttention,
            withPrivateData ? new GuardianDto(row.GuardianName, row.GuardianPhone, row.GuardianEmail) : null,
            history.Select(h => new EnrollmentHistoryDto(h.Id, h.ClassGroupId, h.ClassName,
                h.HoldingKind is null ? null : DbEnum.Camel(h.HoldingKind), h.IsActive, h.StartedAt, h.EndedAt, h.RenewalDate)).ToList());
    }

    public async Task<bool> CanSeeAsync(Guid id, CancellationToken ct)
    {
        var parameters = new DynamicParameters(ClassScopeSql.Parameters(tenant, scope, user));
        parameters.Add("Id", id);
        return await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<bool>(new CommandDefinition($"""
            select exists (select 1 from students st
                           where st.tenant_id = @TenantId and st.school_id = @SchoolId and st.id = @Id and {VisibleStudent});
            """, parameters, session.Transaction, cancellationToken: ct));
    }

    private sealed record ListRow(Guid Id, string FullName, DateOnly? BirthDate, Guid? LevelId, string? LevelName, bool IsActive,
        bool SpecialAttention, long Total);

    private sealed record ClassRow(Guid StudentId, Guid ClassGroupId, string Name, string? HoldingKind, int? RenewalInDays);

    private sealed record ProfileRow(Guid Id, string FullName, DateOnly? BirthDate, string? Gender, Guid? LevelId,
        string? LevelName, bool IsActive, DateTimeOffset? InactiveSince, bool SpecialAttention, string GuardianName,
        string? GuardianPhone, string? GuardianEmail);

    private sealed record HistoryRow(Guid Id, Guid ClassGroupId, string ClassName, string? HoldingKind, bool IsActive,
        DateTimeOffset StartedAt, DateTimeOffset? EndedAt, DateOnly? RenewalDate);
}
