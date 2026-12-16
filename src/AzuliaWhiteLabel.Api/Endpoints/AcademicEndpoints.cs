using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Academics;
using AzuliaWhiteLabel.Application.Classes;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Schools.Commands.SaveSchool;
using AzuliaWhiteLabel.Application.Students;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

/// <summary>Audiences, levels, evaluation periods and school settings (tasks 030, 031, 040).</summary>
internal sealed class AcademicEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        // Retention of inactive students of the network (task 052).
        app.MapGet("/student-retention", async (ISender s, CancellationToken ct) =>
            (await s.Send(new GetStudentRetentionQuery(), ct)).ToHttpResult()).WithTags("Students").RequireMember();
        app.MapPut("/student-retention", async (StudentRetentionDto b, ISender s, CancellationToken ct) =>
            (await s.Send(new SaveStudentRetentionCommand(b.Days), ct)).ToHttpResult()).WithTags("Students").RequireTenantAdmin();

        var audiences = app.MapGroup("/audiences").WithTags("Academics");
        audiences.MapGet("/", async (ISender s, CancellationToken ct) => (await s.Send(new ListAudiencesQuery(), ct)).ToHttpResult())
            .RequireMember();
        audiences.MapPost("/", async (CreateAudienceCommand c, ISender s, CancellationToken ct) =>
            (await s.Send(c, ct)).ToCreatedResult(id => $"/api/audiences/{id}")).RequireTenantAdmin();
        audiences.MapPut("/{id:guid}", async (Guid id, NameBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new RenameAudienceCommand(id, b.Name), ct)).ToHttpResult()).RequireTenantAdmin();
        audiences.MapDelete("/{id:guid}", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new DeleteAudienceCommand(id), ct)).ToHttpResult()).RequireTenantAdmin();

        var levels = app.MapGroup("/levels").WithTags("Academics");
        levels.MapGet("/", async (bool? includeInactive, ISender s, CancellationToken ct) =>
            (await s.Send(new ListLevelsQuery(includeInactive ?? false), ct)).ToHttpResult()).RequireMember();
        levels.MapPost("/", async (LevelBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new SaveLevelCommand(null, b.Name, b.AudienceId, b.IsActive, b.Competencies), ct))
            .ToCreatedResult(id => $"/api/levels/{id}")).RequireTenantAdmin();
        levels.MapPut("/{id:guid}", async (Guid id, LevelBody b, ISender s, CancellationToken ct) =>
            ((Result)await s.Send(new SaveLevelCommand(id, b.Name, b.AudienceId, b.IsActive, b.Competencies), ct)).ToHttpResult())
            .RequireTenantAdmin();
        levels.MapPut("/order", async (ReorderLevelsCommand c, ISender s, CancellationToken ct) =>
            (await s.Send(c, ct)).ToHttpResult()).RequireTenantAdmin();

        var school = app.MapGroup("/school").WithTags("School settings");
        school.MapPut("/details", async (SchoolDetailsBody b, ISchoolScope scope, ISender s, CancellationToken ct) =>
            (await s.Send(new UpdateSchoolCommand(scope.SchoolId, b.Name, b.City, b.State, b.ZipCode), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageSchoolSettings);
        school.MapGet("/settings", async (ISender s, CancellationToken ct) =>
            (await s.Send(new GetSchoolSettingsQuery(), ct)).ToHttpResult()).RequireSchool(Permission.ManageSchoolSettings);
        school.MapPut("/settings", async (UpdateSchoolSettingsCommand c, ISender s, CancellationToken ct) =>
            (await s.Send(c, ct)).ToHttpResult()).RequireSchool(Permission.ManageSchoolSettings);
        school.MapGet("/evaluation-periods", async (ISender s, CancellationToken ct) =>
            (await s.Send(new ListEvaluationPeriodsQuery(), ct)).ToHttpResult()).RequireSchool(Permission.ViewEvaluations);
        school.MapPost("/evaluation-periods", async (OpenEvaluationPeriodCommand c, ISender s, CancellationToken ct) =>
            (await s.Send(c, ct)).ToCreatedResult(id => $"/api/school/evaluation-periods/{id}"))
            .RequireSchool(Permission.ManageSchoolSettings);
        school.MapPost("/evaluation-periods/{id:guid}/close", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new CloseEvaluationPeriodCommand(id), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageSchoolSettings);
    }

    private sealed record NameBody(string Name);

    private sealed record LevelBody(string Name, Guid? AudienceId, bool IsActive, IReadOnlyList<CompetencyInput> Competencies);

    private sealed record SchoolDetailsBody(string Name, string? City, string? State, string? ZipCode);
}

/// <summary>Classes and students of the active school (tasks 041–044).</summary>
internal sealed class ClassAndStudentEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var classes = app.MapGroup("/classes").WithTags("Classes");
        classes.MapGet("/", async (bool? includeInactive, ISender s, CancellationToken ct) =>
            (await s.Send(new ListClassGroupsQuery(includeInactive ?? false), ct)).ToHttpResult())
            .RequireSchool(Permission.ViewClasses);
        classes.MapGet("/staff", async (ISender s, CancellationToken ct) =>
            (await s.Send(new ListClassStaffQuery(), ct)).ToHttpResult()).RequireSchool(Permission.ManageClasses);
        classes.MapGet("/{id:guid}", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new GetClassGroupQuery(id), ct)).ToHttpResult()).RequireSchool(Permission.ViewClasses);
        classes.MapPost("/", async (ClassBody b, ISender s, CancellationToken ct) =>
            (await s.Send(b.ToCommand(null), ct)).ToCreatedResult(id => $"/api/classes/{id}"))
            .RequireSchool(Permission.ManageClasses);
        classes.MapPut("/{id:guid}", async (Guid id, ClassBody b, ISender s, CancellationToken ct) =>
            ((Result)await s.Send(b.ToCommand(id), ct)).ToHttpResult()).RequireSchool(Permission.ManageClasses);
        classes.MapPost("/{id:guid}/activate", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new SetClassGroupActiveCommand(id, true), ct)).ToHttpResult()).RequireSchool(Permission.ManageClasses);
        classes.MapPost("/{id:guid}/deactivate", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new SetClassGroupActiveCommand(id, false), ct)).ToHttpResult()).RequireSchool(Permission.ManageClasses);
        classes.MapPut("/{id:guid}/holding-name", async (Guid id, NameBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new RenameHoldingClassCommand(id, b.Name), ct)).ToHttpResult()).RequireSchool(Permission.ManageClasses);

        var students = app.MapGroup("/students").WithTags("Students");
        students.MapGet("/", async (string? search, Guid? classGroupId, Guid? levelId, bool? withoutLevel, string? status,
                int? page, int? pageSize, ISender s, CancellationToken ct) =>
            (await s.Send(new ListStudentsQuery(new StudentFilter(search, classGroupId, levelId, withoutLevel ?? false,
                status, page ?? 1, pageSize ?? 25)), ct)).ToHttpResult())
            .RequireSchool(Permission.ViewStudents);
        students.MapGet("/{id:guid}", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new GetStudentQuery(id), ct)).ToHttpResult()).RequireSchool(Permission.ViewStudents);
        students.MapPost("/", async (CreateStudentCommand c, ISender s, CancellationToken ct) =>
            (await s.Send(c, ct)).ToCreatedResult(id => $"/api/students/{id}")).RequireSchool(Permission.ManageStudents);
        students.MapPut("/{id:guid}", async (Guid id, StudentInput b, ISender s, CancellationToken ct) =>
            (await s.Send(new UpdateStudentCommand(id, b), ct)).ToHttpResult()).RequireSchool(Permission.ManageStudents);
        students.MapPost("/{id:guid}/enroll", async (Guid id, EnrollBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new EnrollStudentCommand(id, b.ClassGroupId, b.LevelId), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageStudents);
        students.MapPost("/{id:guid}/unenroll", async (Guid id, EnrollBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new UnenrollStudentCommand(id, b.ClassGroupId), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageStudents);
        students.MapPost("/{id:guid}/move", async (Guid id, MoveBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new MoveStudentCommand(id, b.FromClassGroupId, b.ToClassGroupId, b.LevelId), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageStudents);
        // Import (049) and bulk removal (050) from a spreadsheet; apply=false is the dry run.
        students.MapGet("/import/template.xlsx", async (ISender s, CancellationToken ct) =>
                (await s.Send(new GetImportTemplateQuery(), ct)) is var file && file.IsSuccess
                    ? TypedResults.File(file.Value, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "modelo-alunos.xlsx")
                    : (IResult)new ErrorHttpResult(file.Error))
            .RequireSchool(Permission.ManageStudents);
        students.MapPost("/import", async Task<IResult> (bool? apply, HttpRequest request, ISender s, CancellationToken ct) =>
        {
            if (!request.HasFormContentType || (await request.ReadFormAsync(ct)).Files.GetFile("file") is not { } file)
                return new ErrorHttpResult(ImportErrors.FileInvalid);
            await using var stream = file.OpenReadStream();
            return (await s.Send(new ImportStudentsCommand(stream, file.FileName, apply ?? false), ct)).ToHttpResult();
        }).RequireSchool(Permission.ManageStudents).DisableAntiforgery()
          .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(5 * 1024 * 1024));
        students.MapPost("/bulk-removal", async Task<IResult> (bool? apply, HttpRequest request, ISender s, CancellationToken ct) =>
        {
            if (!request.HasFormContentType || (await request.ReadFormAsync(ct)).Files.GetFile("file") is not { } file)
                return new ErrorHttpResult(ImportErrors.FileInvalid);
            await using var stream = file.OpenReadStream();
            return (await s.Send(new RemoveStudentsCommand(stream, file.FileName, apply ?? false), ct)).ToHttpResult();
        }).RequireSchool(Permission.ManageStudents).DisableAntiforgery()
          .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(5 * 1024 * 1024));
        students.MapGet("/{id:guid}/history", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new GetStudentHistoryQuery(id), ct)).ToHttpResult()).RequireSchool(Permission.ViewStudents);
        students.MapPut("/{id:guid}/enrollments/{enrollmentId:guid}/renewal", async (Guid id, Guid enrollmentId, RenewalBody b,
                ISender s, CancellationToken ct) => (await s.Send(new SetRenewalDateCommand(id, enrollmentId, b.Date), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageStudents);
        students.MapGet("/{id:guid}/notes", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new ListStudentNotesQuery(id), ct)).ToHttpResult()).RequireSchool(Permission.ViewStudents);
        students.MapPost("/{id:guid}/notes", async (Guid id, NoteBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new AddStudentNoteCommand(id, b.Body), ct)).ToCreatedResult(n => $"/api/students/{id}/notes/{n}"))
            .RequireSchool(Permission.ViewStudents);
        students.MapDelete("/{id:guid}/notes/{noteId:guid}", async (Guid id, Guid noteId, ISender s, CancellationToken ct) =>
            (await s.Send(new DeleteStudentNoteCommand(id, noteId), ct)).ToHttpResult()).RequireSchool(Permission.ViewStudents);
        students.MapPost("/{id:guid}/deactivate", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new DeactivateStudentCommand(id), ct)).ToHttpResult()).RequireSchool(Permission.ManageStudents);
        students.MapPost("/{id:guid}/reactivate", async (Guid id, EnrollBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new ReactivateStudentCommand(id, b.ClassGroupId, b.LevelId), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageStudents);
    }

    private sealed record NameBody(string Name);

    private sealed record NoteBody(string Body);

    private sealed record RenewalBody(DateOnly? Date);

    private sealed record EnrollBody(Guid ClassGroupId, Guid? LevelId);

    private sealed record MoveBody(Guid FromClassGroupId, Guid ToClassGroupId, Guid? LevelId);

    private sealed record ClassBody(
        string Name, Guid? LevelId, Guid? TeacherId, int? Capacity, string? Location, Guid? AudienceId,
        IReadOnlyList<ScheduleDto>? Schedules, IReadOnlyList<Guid>? CoordinatorIds)
    {
        public SaveClassGroupCommand ToCommand(Guid? id) => new(id, Name, LevelId, TeacherId, Capacity, Location, AudienceId,
            Schedules ?? [], CoordinatorIds ?? []);
    }
}
