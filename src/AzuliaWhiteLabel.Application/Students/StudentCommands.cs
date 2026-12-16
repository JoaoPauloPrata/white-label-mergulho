using System.Text.Json;
using AzuliaWhiteLabel.Application.Academics;
using AzuliaWhiteLabel.Application.Classes;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Notifications;
using AzuliaWhiteLabel.Domain.Notifications;
using AzuliaWhiteLabel.Domain.Academics;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Classes;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Students;
using Mediator;

namespace AzuliaWhiteLabel.Application.Students;

public sealed record ListStudentsQuery(StudentFilter Filter) : IQuery<Result<StudentPageDto>>;

public sealed record GetStudentQuery(Guid Id) : IQuery<Result<StudentProfileDto>>;

/// <param name="Gender">"female", "male", "other" or null.</param>
public sealed record StudentInput(
    string FullName, DateOnly? BirthDate, string? Gender, Guid? LevelId, string GuardianName, string? GuardianPhone,
    string? GuardianEmail, bool SpecialAttention);

/// <summary>Student and the first enrollment in one transaction: a failed enrollment leaves no orphan (task 043).</summary>
public sealed record CreateStudentCommand(StudentInput Student, Guid ClassGroupId) : ICommand<Result<Guid>>;

public sealed record UpdateStudentCommand(Guid Id, StudentInput Student) : ICommand<Result>;

/// <param name="LevelId">Level for a student without one entering a regular class (task 044).</param>
public sealed record EnrollStudentCommand(Guid StudentId, Guid ClassGroupId, Guid? LevelId) : ICommand<Result>;

public sealed record UnenrollStudentCommand(Guid StudentId, Guid ClassGroupId) : ICommand<Result>;

/// <summary>Ends the enrollment in one class and starts it in another, in one transaction (Azulia FUNC-03).</summary>
public sealed record MoveStudentCommand(Guid StudentId, Guid FromClassGroupId, Guid ToClassGroupId, Guid? LevelId)
    : ICommand<Result>;

/// <summary>Ends every enrollment and parks the student in the "inactive" holding class.</summary>
public sealed record DeactivateStudentCommand(Guid Id) : ICommand<Result>;

public sealed record ReactivateStudentCommand(Guid Id, Guid ClassGroupId, Guid? LevelId) : ICommand<Result>;

internal sealed class ListStudentsHandler(IStudentQueries queries) : IQueryHandler<ListStudentsQuery, Result<StudentPageDto>>
{
    public async ValueTask<Result<StudentPageDto>> Handle(ListStudentsQuery query, CancellationToken ct)
    {
        var filter = query.Filter with
        {
            Page = Math.Max(1, query.Filter.Page),
            PageSize = Math.Clamp(query.Filter.PageSize, 1, 100)
        };
        return Result.Success(await queries.ListAsync(filter, ct));
    }
}

internal sealed class GetStudentHandler(IStudentQueries queries, ISchoolScope scope, IStudentRetentionStore retention)
    : IQueryHandler<GetStudentQuery, Result<StudentProfileDto>>
{
    public async ValueTask<Result<StudentProfileDto>> Handle(GetStudentQuery query, CancellationToken ct)
    {
        if (!await queries.CanSeeAsync(query.Id, ct)) return Result.Failure<StudentProfileDto>(StudentErrors.NotFound);
        if (await queries.GetProfileAsync(query.Id, scope.Has(Permission.ViewStudentPrivateData), ct) is not { } profile)
            return Result.Failure<StudentProfileDto>(StudentErrors.NotFound);
        if (profile.InactiveSince is { } since && await retention.GetRetentionDaysAsync(ct) is { } days)
            profile = profile with { DeletesAt = since.AddDays(days) };
        return Result.Success(profile);
    }
}

/// <summary>Shared rules of enrolling a student in a class of the active school.</summary>
internal sealed class EnrollmentService(
    IClassGroupRepository groups, IClassVisibility visibility, IEnrollmentRepository enrollments,
    ILevelRepository levels, ISchoolScope scope, ITenantContext tenant)
{
    public async Task<Result<ClassGroup>> LoadTargetAsync(Guid classGroupId, CancellationToken ct)
    {
        var group = await groups.GetAsync(classGroupId, ct);
        if (group is null || group.SchoolId != scope.SchoolId || !await visibility.CanSeeAsync(group.Id, ct))
            return Result.Failure<ClassGroup>(ClassGroupErrors.NotFound);
        if (!group.IsActive) return Result.Failure<ClassGroup>(ClassGroupErrors.Inactive);
        return Result.Success(group);
    }

    public async Task<Result> EnrollAsync(Student student, ClassGroup group, Guid? levelId, DateTimeOffset now, CancellationToken ct)
    {
        if (!group.IsHolding)
        {
            // A student without level gets one when entering a regular class: the chosen one, or the class level.
            if (student.LevelId is null)
            {
                var level = levelId ?? group.LevelId;
                if (level is null) return Result.Failure(StudentErrors.LevelRequired);
                if (await levels.GetAsync(level.Value, ct) is null) return Result.Failure(AcademicErrors.LevelNotFound);
                student.SetLevel(level, now);
            }

            if (group.Capacity is { } capacity && await enrollments.CountActiveAsync(group.Id, ct) >= capacity)
                return Result.Failure(StudentErrors.ClassFull);
        }

        return await enrollments.AddAsync(Enrollment.Start(tenant.TenantId, scope.SchoolId, student.Id, group.Id, now), ct);
    }

    /// <summary>Holding enrollments end when the student enters a regular class (they only mean "waiting").</summary>
    public async Task EndHoldingAsync(Student student, IReadOnlyCollection<ClassGroup> keep, DateTimeOffset now, CancellationToken ct)
    {
        foreach (var enrollment in await enrollments.GetActiveAsync(student.Id, ct))
        {
            if (keep.Any(g => g.Id == enrollment.ClassGroupId)) continue;
            var group = await groups.GetAsync(enrollment.ClassGroupId, ct);
            if (group is { IsHolding: true })
            {
                enrollment.End(now);
                await enrollments.UpdateAsync(enrollment, ct);
            }
        }
    }

    public static Result<StudentData> ToData(StudentInput input)
    {
        Gender? gender = null;
        if (!string.IsNullOrWhiteSpace(input.Gender))
        {
            var match = Enum.GetValues<Gender>()
                .Where(g => JsonNamingPolicy.CamelCase.ConvertName(g.ToString()) == input.Gender).ToList();
            if (match.Count == 0) return Result.Failure<StudentData>(GeneralErrors.ValidationFailed);
            gender = match[0];
        }

        PhoneNumber? phone = null;
        if (!string.IsNullOrWhiteSpace(input.GuardianPhone))
        {
            var parsed = PhoneNumber.Create(input.GuardianPhone);
            if (parsed.IsFailure) return Result.Failure<StudentData>(parsed.Error);
            phone = parsed.Value;
        }

        EmailAddress? email = null;
        if (!string.IsNullOrWhiteSpace(input.GuardianEmail))
        {
            var parsed = EmailAddress.Create(input.GuardianEmail);
            if (parsed.IsFailure) return Result.Failure<StudentData>(parsed.Error);
            email = parsed.Value;
        }

        return Result.Success(new StudentData(input.FullName, input.BirthDate, gender, input.LevelId,
            new Guardian(input.GuardianName, phone, email), input.SpecialAttention));
    }
}

internal sealed class CreateStudentHandler(
    IStudentRepository students, EnrollmentService enrollment, ILevelRepository levels, ISchoolScope scope,
    ITenantContext tenant, INotifier notifier, INotificationRecipients recipients, TimeProvider clock) : ICommandHandler<CreateStudentCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(CreateStudentCommand command, CancellationToken ct)
    {
        var data = EnrollmentService.ToData(command.Student);
        if (data.IsFailure) return Result.Failure<Guid>(data.Error);
        if (data.Value.LevelId is { } levelId && await levels.GetAsync(levelId, ct) is null)
            return Result.Failure<Guid>(AcademicErrors.LevelNotFound);

        var target = await enrollment.LoadTargetAsync(command.ClassGroupId, ct);
        if (target.IsFailure) return Result.Failure<Guid>(target.Error);

        var now = clock.GetUtcNow();
        var student = Student.Create(tenant.TenantId, scope.SchoolId, data.Value, now);
        if (student.IsFailure) return Result.Failure<Guid>(student.Error);

        await students.AddAsync(student.Value, ct);
        var enrolled = await enrollment.EnrollAsync(student.Value, target.Value, null, now, ct);
        if (enrolled.IsFailure) return Result.Failure<Guid>(enrolled.Error); // rollback drops the student too

        await students.UpdateAsync(student.Value, ct); // level may have been set by the enrollment
        await notifier.NotifyAsync(scope.SchoolId, await recipients.ManagementAsync(scope.SchoolId, ct), NotificationType.StudentCreated,
            new Dictionary<string, string> { ["studentId"] = student.Value.Id.ToString(), ["name"] = student.Value.FullName }, ct: ct);
        return Result.Success(student.Value.Id);
    }
}

internal sealed class UpdateStudentHandler(
    IStudentRepository students, IStudentQueries queries, ILevelRepository levels, ISchoolScope scope, TimeProvider clock)
    : ICommandHandler<UpdateStudentCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateStudentCommand command, CancellationToken ct)
    {
        var student = await students.GetAsync(command.Id, ct);
        if (student is null || student.SchoolId != scope.SchoolId || !await queries.CanSeeAsync(student.Id, ct))
            return Result.Failure(StudentErrors.NotFound);

        var data = EnrollmentService.ToData(command.Student);
        if (data.IsFailure) return data;
        if (data.Value.LevelId is { } levelId && await levels.GetAsync(levelId, ct) is null)
            return Result.Failure(AcademicErrors.LevelNotFound);

        var updated = student.Update(data.Value, clock.GetUtcNow());
        if (updated.IsFailure) return updated;
        await students.UpdateAsync(student, ct);
        return Result.Success();
    }
}

internal sealed class EnrollStudentHandler(
    IStudentRepository students, IStudentQueries queries, EnrollmentService enrollment, ISchoolScope scope, TimeProvider clock)
    : ICommandHandler<EnrollStudentCommand, Result>
{
    public async ValueTask<Result> Handle(EnrollStudentCommand command, CancellationToken ct)
    {
        var student = await students.GetAsync(command.StudentId, ct);
        if (student is null || student.SchoolId != scope.SchoolId || !await queries.CanSeeAsync(student.Id, ct))
            return Result.Failure(StudentErrors.NotFound);

        var target = await enrollment.LoadTargetAsync(command.ClassGroupId, ct);
        if (target.IsFailure) return target;

        var now = clock.GetUtcNow();
        var enrolled = await enrollment.EnrollAsync(student, target.Value, command.LevelId, now, ct);
        if (enrolled.IsFailure) return enrolled;
        if (!target.Value.IsHolding) await enrollment.EndHoldingAsync(student, [target.Value], now, ct);
        student.Reactivate(now);
        await students.UpdateAsync(student, ct);
        return Result.Success();
    }
}

internal sealed class UnenrollStudentHandler(
    IStudentRepository students, IEnrollmentRepository enrollments, IClassGroupRepository groups, IStudentQueries queries,
    ISchoolScope scope, ITenantContext tenant, TimeProvider clock) : ICommandHandler<UnenrollStudentCommand, Result>
{
    public async ValueTask<Result> Handle(UnenrollStudentCommand command, CancellationToken ct)
    {
        var student = await students.GetAsync(command.StudentId, ct);
        if (student is null || student.SchoolId != scope.SchoolId || !await queries.CanSeeAsync(student.Id, ct))
            return Result.Failure(StudentErrors.NotFound);

        var active = await enrollments.GetActiveAsync(student.Id, ct);
        var enrollment = active.FirstOrDefault(e => e.ClassGroupId == command.ClassGroupId);
        if (enrollment is null) return Result.Failure(StudentErrors.NotEnrolled);

        var now = clock.GetUtcNow();
        enrollment.End(now);
        await enrollments.UpdateAsync(enrollment, ct);

        // Never leave an active student without any class: park in "awaiting distribution".
        if (active.Count == 1)
        {
            var waiting = await groups.GetHoldingAsync(scope.SchoolId, HoldingKind.PendingDistribution, ct);
            if (waiting is not null && waiting.Id != command.ClassGroupId)
                await enrollments.AddAsync(Enrollment.Start(tenant.TenantId, scope.SchoolId, student.Id, waiting.Id, now), ct);
        }
        return Result.Success();
    }
}

internal sealed class MoveStudentHandler(
    IStudentRepository students, IEnrollmentRepository enrollments, IStudentQueries queries, EnrollmentService enrollment,
    ISchoolScope scope, TimeProvider clock) : ICommandHandler<MoveStudentCommand, Result>
{
    public async ValueTask<Result> Handle(MoveStudentCommand command, CancellationToken ct)
    {
        var student = await students.GetAsync(command.StudentId, ct);
        if (student is null || student.SchoolId != scope.SchoolId || !await queries.CanSeeAsync(student.Id, ct))
            return Result.Failure(StudentErrors.NotFound);

        var current = (await enrollments.GetActiveAsync(student.Id, ct)).FirstOrDefault(e => e.ClassGroupId == command.FromClassGroupId);
        if (current is null) return Result.Failure(StudentErrors.NotEnrolled);

        var target = await enrollment.LoadTargetAsync(command.ToClassGroupId, ct);
        if (target.IsFailure) return target;

        var now = clock.GetUtcNow();
        current.End(now);
        await enrollments.UpdateAsync(current, ct);

        // Any failure from here rolls back the end above: the student never stays without the old enrollment.
        var enrolled = await enrollment.EnrollAsync(student, target.Value, command.LevelId, now, ct);
        if (enrolled.IsFailure) return enrolled;
        if (!target.Value.IsHolding) await enrollment.EndHoldingAsync(student, [target.Value], now, ct);
        await students.UpdateAsync(student, ct);
        return Result.Success();
    }
}

internal sealed class DeactivateStudentHandler(
    IStudentRepository students, IEnrollmentRepository enrollments, IClassGroupRepository groups, IStudentQueries queries,
    ISchoolScope scope, ITenantContext tenant, TimeProvider clock) : ICommandHandler<DeactivateStudentCommand, Result>
{
    public async ValueTask<Result> Handle(DeactivateStudentCommand command, CancellationToken ct)
    {
        var student = await students.GetAsync(command.Id, ct);
        if (student is null || student.SchoolId != scope.SchoolId || !await queries.CanSeeAsync(student.Id, ct))
            return Result.Failure(StudentErrors.NotFound);

        var now = clock.GetUtcNow();
        foreach (var enrollment in await enrollments.GetActiveAsync(student.Id, ct))
        {
            enrollment.End(now);
            await enrollments.UpdateAsync(enrollment, ct);
        }

        if (await groups.GetHoldingAsync(scope.SchoolId, HoldingKind.Inactive, ct) is { } inactive)
            await enrollments.AddAsync(Enrollment.Start(tenant.TenantId, scope.SchoolId, student.Id, inactive.Id, now), ct);

        student.Deactivate(now);
        await students.UpdateAsync(student, ct);
        return Result.Success();
    }
}

internal sealed class ReactivateStudentHandler(
    IStudentRepository students, IEnrollmentRepository enrollments, EnrollmentService enrollment, ISchoolScope scope,
    TimeProvider clock) : ICommandHandler<ReactivateStudentCommand, Result>
{
    public async ValueTask<Result> Handle(ReactivateStudentCommand command, CancellationToken ct)
    {
        var student = await students.GetAsync(command.Id, ct);
        if (student is null || student.SchoolId != scope.SchoolId) return Result.Failure(StudentErrors.NotFound);

        var target = await enrollment.LoadTargetAsync(command.ClassGroupId, ct);
        if (target.IsFailure) return target;

        var now = clock.GetUtcNow();
        foreach (var active in await enrollments.GetActiveAsync(student.Id, ct))
        {
            active.End(now);
            await enrollments.UpdateAsync(active, ct);
        }

        var enrolled = await enrollment.EnrollAsync(student, target.Value, command.LevelId, now, ct);
        if (enrolled.IsFailure) return enrolled;
        student.Reactivate(now);
        await students.UpdateAsync(student, ct);
        return Result.Success();
    }
}
