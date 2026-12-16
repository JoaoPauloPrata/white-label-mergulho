using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Evaluations;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Evaluations;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

/// <summary>Pedagogical evaluation (tasks 070–073).</summary>
internal sealed class EvaluationEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var model = app.MapGroup("/evaluation-model").WithTags("Evaluations");
        model.MapGet("/", async (ISender s, CancellationToken ct) => (await s.Send(new GetEvaluationModelQuery(), ct)).ToHttpResult())
            .RequireMember();
        model.MapPut("/", async (EvaluationModel m, ISender s, CancellationToken ct) =>
            (await s.Send(new SaveEvaluationModelCommand(m), ct)).ToHttpResult()).RequireTenantAdmin();

        var group = app.MapGroup("/evaluations").WithTags("Evaluations");
        group.MapGet("/", async (Guid? periodId, Guid? classGroupId, string? status, string? search, ISender s, CancellationToken ct) =>
            (await s.Send(new ListEvaluationsQuery(periodId, new EvaluationFilter(classGroupId, status, search)), ct)).ToHttpResult())
            .RequireSchool(Permission.ViewEvaluations);
        group.MapGet("/{id:guid}", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new GetEvaluationQuery(id), ct)).ToHttpResult()).RequireSchool(Permission.ViewEvaluations);
        group.MapPost("/", async (StartEvaluationCommand c, ISender s, CancellationToken ct) =>
            (await s.Send(c, ct)).ToCreatedResult(id => $"/api/evaluations/{id}")).RequireSchool(Permission.EvaluateStudents);
        group.MapPut("/{id:guid}", async (Guid id, GradesBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new SaveEvaluationCommand(id, b.CompetencyGrades ?? new Dictionary<Guid, string?>(),
                b.AttitudeOptions ?? [], b.Notes), ct)).ToHttpResult()).RequireSchool(Permission.EvaluateStudents);
        group.MapPost("/{id:guid}/submit", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new SubmitEvaluationCommand(id), ct)).ToHttpResult()).RequireSchool(Permission.EvaluateStudents);
        // The handler decides: coordinators/managers/admins, or the evaluator when the school allows self-approval.
        group.MapPost("/{id:guid}/approve", async (Guid id, NotesBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new ApproveEvaluationCommand(id, b.Notes), ct)).ToHttpResult()).RequireSchool(Permission.EvaluateStudents);
        group.MapPost("/{id:guid}/reject", async (Guid id, ReasonBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new RejectEvaluationCommand(id, b.Reason ?? string.Empty), ct)).ToHttpResult())
            .RequireSchool(Permission.EvaluateStudents);
        group.MapPost("/{id:guid}/promotion", async (Guid id, PromotionBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new DecidePromotionCommand(id, b.Promote), ct)).ToHttpResult()).RequireSchool(Permission.ManageStudents);

        app.MapGet("/students/{studentId:guid}/evaluations", async (Guid studentId, ISender s, CancellationToken ct) =>
            (await s.Send(new ListStudentEvaluationsQuery(studentId), ct)).ToHttpResult())
            .WithTags("Evaluations").RequireSchool(Permission.ViewEvaluations);
    }

    private sealed record GradesBody(IReadOnlyDictionary<Guid, string?>? CompetencyGrades, IReadOnlyList<string?>? AttitudeOptions, string? Notes);

    private sealed record NotesBody(string? Notes);

    private sealed record ReasonBody(string? Reason);

    private sealed record PromotionBody(bool Promote);
}
