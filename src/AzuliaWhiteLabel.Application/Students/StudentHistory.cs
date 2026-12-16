using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Students;
using Mediator;

namespace AzuliaWhiteLabel.Application.Students;

/// <summary>Attendance per evaluation period and level timeline of a student (task 046).</summary>
public sealed record StudentHistoryDto(IReadOnlyList<PeriodAttendanceDto> Attendance, IReadOnlyList<LevelChangeDto> Levels);

public sealed record PeriodAttendanceDto(Guid? PeriodId, string? PeriodName, DateOnly? StartDate, DateOnly? EndDate, int Present, int Absent);

public sealed record LevelChangeDto(string? FromLevel, string? ToLevel, string? ChangedBy, DateTimeOffset ChangedAt, Guid? EvaluationId);

/// <param name="CanDelete">The author or who manages students.</param>
public sealed record StudentNoteDto(Guid Id, string Body, Guid AuthorId, string? AuthorName, DateTimeOffset CreatedAt, bool CanDelete = false);

public interface IStudentHistoryStore
{
    Task<StudentHistoryDto> HistoryAsync(Guid studentId, CancellationToken ct);
    Task<IReadOnlyList<StudentNoteDto>> NotesAsync(Guid studentId, CancellationToken ct);
    Task AddNoteAsync(Guid id, Guid studentId, Guid authorId, string body, DateTimeOffset now, CancellationToken ct);
    Task<Guid?> NoteAuthorAsync(Guid studentId, Guid noteId, CancellationToken ct);
    Task DeleteNoteAsync(Guid noteId, CancellationToken ct);
}

public static class StudentNoteErrors
{
    public static readonly Error Invalid = Error.Validation("StudentNote.Invalid");
    public static readonly Error NotFound = Error.NotFound("StudentNote.NotFound");
    public static readonly Error NotAuthor = Error.Forbidden("StudentNote.NotAuthor");
}

public sealed record GetStudentHistoryQuery(Guid StudentId) : IQuery<Result<StudentHistoryDto>>;

/// <summary>Sets or clears the re-enrollment date of an active enrollment (task 047).</summary>
public sealed record SetRenewalDateCommand(Guid StudentId, Guid EnrollmentId, DateOnly? Date) : ICommand<Result>;

internal sealed class SetRenewalDateHandler(IStudentQueries students, IEnrollmentRepository enrollments)
    : ICommandHandler<SetRenewalDateCommand, Result>
{
    public async ValueTask<Result> Handle(SetRenewalDateCommand command, CancellationToken ct)
    {
        if (!await students.CanSeeAsync(command.StudentId, ct)) return Result.Failure(StudentErrors.NotFound);
        var enrollment = (await enrollments.GetActiveAsync(command.StudentId, ct)).FirstOrDefault(e => e.Id == command.EnrollmentId);
        if (enrollment is null) return Result.Failure(StudentErrors.NotFound);
        enrollment.SetRenewalDate(command.Date);
        await enrollments.UpdateAsync(enrollment, ct);
        return Result.Success();
    }
}
public sealed record ListStudentNotesQuery(Guid StudentId) : IQuery<Result<IReadOnlyList<StudentNoteDto>>>;
public sealed record AddStudentNoteCommand(Guid StudentId, string Body) : ICommand<Result<Guid>>;
public sealed record DeleteStudentNoteCommand(Guid StudentId, Guid NoteId) : ICommand<Result>;

internal sealed class GetStudentHistoryHandler(IStudentQueries students, IStudentHistoryStore store)
    : IQueryHandler<GetStudentHistoryQuery, Result<StudentHistoryDto>>
{
    public async ValueTask<Result<StudentHistoryDto>> Handle(GetStudentHistoryQuery query, CancellationToken ct)
        => await students.CanSeeAsync(query.StudentId, ct)
            ? Result.Success(await store.HistoryAsync(query.StudentId, ct))
            : Result.Failure<StudentHistoryDto>(StudentErrors.NotFound);
}

internal sealed class ListStudentNotesHandler(IStudentQueries students, IStudentHistoryStore store, ICurrentUser user, ISchoolScope scope)
    : IQueryHandler<ListStudentNotesQuery, Result<IReadOnlyList<StudentNoteDto>>>
{
    public async ValueTask<Result<IReadOnlyList<StudentNoteDto>>> Handle(ListStudentNotesQuery query, CancellationToken ct)
    {
        if (!await students.CanSeeAsync(query.StudentId, ct)) return Result.Failure<IReadOnlyList<StudentNoteDto>>(StudentErrors.NotFound);
        var manage = scope.Has(Permission.ManageStudents);
        return Result.Success<IReadOnlyList<StudentNoteDto>>((await store.NotesAsync(query.StudentId, ct))
            .Select(n => n with { CanDelete = manage || n.AuthorId == user.UserId }).ToList());
    }
}

internal sealed class AddStudentNoteHandler(IStudentQueries students, IStudentHistoryStore store, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<AddStudentNoteCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(AddStudentNoteCommand command, CancellationToken ct)
    {
        if (!await students.CanSeeAsync(command.StudentId, ct)) return Result.Failure<Guid>(StudentErrors.NotFound);
        var body = command.Body?.Trim() ?? "";
        if (body.Length is 0 or > 2000) return Result.Failure<Guid>(StudentNoteErrors.Invalid);
        var id = Guid.CreateVersion7();
        await store.AddNoteAsync(id, command.StudentId, user.UserId, body, clock.GetUtcNow(), ct);
        return Result.Success(id);
    }
}

/// <summary>The author removes the own note; who manages students removes any.</summary>
internal sealed class DeleteStudentNoteHandler(IStudentQueries students, IStudentHistoryStore store, ICurrentUser user, ISchoolScope scope)
    : ICommandHandler<DeleteStudentNoteCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteStudentNoteCommand command, CancellationToken ct)
    {
        if (!await students.CanSeeAsync(command.StudentId, ct)) return Result.Failure(StudentErrors.NotFound);
        var author = await store.NoteAuthorAsync(command.StudentId, command.NoteId, ct);
        if (author is null) return Result.Failure(StudentNoteErrors.NotFound);
        if (author != user.UserId && !scope.Has(Permission.ManageStudents)) return Result.Failure(StudentNoteErrors.NotAuthor);
        await store.DeleteNoteAsync(command.NoteId, ct);
        return Result.Success();
    }
}
