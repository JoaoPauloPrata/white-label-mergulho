using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Students;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Students;

internal sealed class StudentHistoryStore(DbSession session, ITenantContext tenant) : IStudentHistoryStore
{
    public async Task<StudentHistoryDto> HistoryAsync(Guid studentId, CancellationToken ct)
    {
        // Lessons outside every period come in one row without period.
        const string sql = """
            select p.id as period_id, p.name as period_name, p.start_date, p.end_date,
                   count(*) filter (where a.status = 'present')::int as present,
                   count(*) filter (where a.status = 'absent')::int as absent
            from attendances a
            join class_sessions cs on cs.tenant_id = a.tenant_id and cs.id = a.session_id
            left join evaluation_periods p on p.tenant_id = cs.tenant_id and p.school_id = cs.school_id
                 and cs.session_date between p.start_date and p.end_date
            where a.tenant_id = @TenantId and a.student_id = @StudentId
            group by p.id, p.name, p.start_date, p.end_date
            order by p.start_date desc nulls last;

            select fl.name as from_level, tl.name as to_level, pr.full_name as changed_by, h.changed_at, h.evaluation_id
            from student_level_history h
            left join levels fl on fl.tenant_id = h.tenant_id and fl.id = h.from_level_id
            left join levels tl on tl.tenant_id = h.tenant_id and tl.id = h.to_level_id
            left join profiles pr on pr.user_id = h.changed_by
            where h.tenant_id = @TenantId and h.student_id = @StudentId
            order by h.changed_at desc;
            """;
        await using var grid = await (await session.GetConnectionAsync(ct)).QueryMultipleAsync(new CommandDefinition(
            sql, new { tenant.TenantId, StudentId = studentId }, session.Transaction, cancellationToken: ct));
        var attendance = (await grid.ReadAsync<PeriodAttendanceDto>()).ToList();
        var levels = (await grid.ReadAsync<LevelChangeDto>()).ToList();
        return new StudentHistoryDto(attendance, levels);
    }

    public async Task<IReadOnlyList<StudentNoteDto>> NotesAsync(Guid studentId, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<StudentNoteDto>(new CommandDefinition("""
            select n.id, n.body, n.author_id, p.full_name as author_name, n.created_at, false as can_delete
            from student_notes n left join profiles p on p.user_id = n.author_id
            where n.tenant_id = @TenantId and n.student_id = @StudentId order by n.created_at desc;
            """, new { tenant.TenantId, StudentId = studentId }, session.Transaction, cancellationToken: ct))).ToList();

    public async Task AddNoteAsync(Guid id, Guid studentId, Guid authorId, string body, DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into student_notes (id, tenant_id, student_id, author_id, body, created_at)
            values (@Id, @TenantId, @StudentId, @AuthorId, @Body, @Now);
            """, new { Id = id, tenant.TenantId, StudentId = studentId, AuthorId = authorId, Body = body, Now = now },
            session.Transaction, cancellationToken: ct));

    public async Task<Guid?> NoteAuthorAsync(Guid studentId, Guid noteId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<Guid?>(new CommandDefinition(
            "select author_id from student_notes where tenant_id = @TenantId and student_id = @StudentId and id = @Id;",
            new { tenant.TenantId, StudentId = studentId, Id = noteId }, session.Transaction, cancellationToken: ct));

    public async Task DeleteNoteAsync(Guid noteId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
            "delete from student_notes where tenant_id = @TenantId and id = @Id;", new { tenant.TenantId, Id = noteId },
            session.Transaction, cancellationToken: ct));
}
