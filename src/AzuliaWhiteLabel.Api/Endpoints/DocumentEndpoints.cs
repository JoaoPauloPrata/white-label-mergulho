using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Documents;
using AzuliaWhiteLabel.Application.Reports;
using AzuliaWhiteLabel.Domain.Access;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

/// <summary>PDF templates (019), evaluation PDF (074) and attendance report PDF (062).</summary>
internal sealed class DocumentEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var templates = app.MapGroup("/document-templates").WithTags("Documents");
        templates.MapGet("/{kind}", async (string kind, ISender s, CancellationToken ct) =>
            (await s.Send(new GetDocumentTemplateQuery(kind), ct)).ToHttpResult()).RequireTenantAdmin();
        templates.MapPut("/{kind}", async (string kind, DocumentTemplate t, ISender s, CancellationToken ct) =>
            (await s.Send(new SaveDocumentTemplateCommand(kind, t), ct)).ToHttpResult()).RequireTenantAdmin();
        templates.MapDelete("/{kind}", async (string kind, ISender s, CancellationToken ct) =>
            (await s.Send(new ResetDocumentTemplateCommand(kind), ct)).ToHttpResult()).RequireTenantAdmin();
        templates.MapGet("/{kind}/preview", async Task<IResult> (string kind, ISender s, CancellationToken ct) =>
        {
            var pdf = await s.Send(new PreviewDocumentQuery(kind), ct);
            return pdf.IsSuccess ? TypedResults.File(pdf.Value, "application/pdf") : new ErrorHttpResult(pdf.Error);
        }).RequireTenantAdmin();

        app.MapPost("/evaluations/{id:guid}/pdf", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new EvaluationPdfCommand(id), ct)) is var link && link.IsSuccess
                ? Results.Ok(new { url = link.Value })
                : new ErrorHttpResult(link.Error))
            .WithTags("Documents").RequireSchool(Permission.ViewEvaluations);

        app.MapGet("/reports/attendance.pdf", async Task<IResult> (DateOnly from, DateOnly to, Guid? classGroupId, ISender s, CancellationToken ct) =>
        {
            var pdf = await s.Send(new AttendanceReportPdfQuery(from, to, classGroupId), ct);
            return pdf.IsSuccess
                ? TypedResults.File(pdf.Value, "application/pdf", $"frequencia-{from:yyyy-MM-dd}-{to:yyyy-MM-dd}.pdf")
                : new ErrorHttpResult(pdf.Error);
        }).WithTags("Documents").RequireSchool(Permission.ViewSchedule);

        // Exportable reports (051), inside the class visibility of the user.
        app.MapGet("/reports/level-progressions.pdf", async (DateOnly from, DateOnly to, ISender s, CancellationToken ct) =>
            File(await s.Send(new LevelProgressionsReportQuery(from, to), ct))).WithTags("Documents").RequireSchool(Permission.ViewStudents);
        app.MapGet("/reports/active-students.pdf", async (ISender s, CancellationToken ct) =>
            File(await s.Send(new ActiveStudentsReportQuery(), ct))).WithTags("Documents").RequireSchool(Permission.ViewStudents);
        app.MapGet("/reports/inactive-students.xlsx", async (DateOnly from, DateOnly to, ISender s, CancellationToken ct) =>
            File(await s.Send(new InactiveStudentsReportQuery(from, to), ct))).WithTags("Documents").RequireSchool(Permission.ViewStudents);
    }

    private static IResult File(AzuliaWhiteLabel.Domain.Common.Result<ReportFile> file)
        => file.IsSuccess
            ? TypedResults.File(file.Value.Content, file.Value.ContentType, file.Value.FileName)
            : new ErrorHttpResult(file.Error);
}
