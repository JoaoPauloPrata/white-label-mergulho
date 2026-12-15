using System.Globalization;
using System.Text.Json;
using AzuliaWhiteLabel.Application.Attendance;
using AzuliaWhiteLabel.Application.Branding;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Evaluations;
using AzuliaWhiteLabel.Domain.Branding;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Evaluations;
using Mediator;

namespace AzuliaWhiteLabel.Application.Documents;

/// <summary>Renders a document of the request tenant with its template, brand and vocabulary.</summary>
internal sealed class DocumentService(
    IDocumentTemplateStore templates, IBrandingQueries branding, ITenantBrandingRepository brandingRepository,
    IFileStorage storage, IPdfRenderer renderer)
{
    public async Task<byte[]> RenderAsync(DocumentKind kind, DocumentContent content, CancellationToken ct)
    {
        var vocabulary = await branding.GetVocabularyAsync(ct);
        var template = ((await templates.GetAsync(kind, ct)) ?? DocumentTemplate.DefaultFor(kind)).Over(DocumentTemplate.DefaultFor(kind));
        template = template with
        {
            Title = Render(vocabulary, template.Title), Header = Render(vocabulary, template.Header),
            Footer = Render(vocabulary, template.Footer)
        };

        var brand = await branding.GetAsync(ct);
        byte[]? logo = null;
        if (template.ShowLogo && (await brandingRepository.GetAsync(ct)).Assets.TryGetValue(BrandAsset.Logo, out var path)
            && await storage.OpenAsync(path, ct) is { } file)
        {
            await using var stream = file.Content;
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, ct);
            logo = buffer.ToArray();
        }

        return renderer.Render(content with { Title = template.Title ?? content.Title }, template,
            new DocumentBrand(brand.ProductName, brand.Theme.Primary, logo));
    }

    public static string? Render(Vocabulary vocabulary, string? text) => text is null ? null : vocabulary.Render(text);

    public static bool TryParseKind(string value, out DocumentKind kind)
    {
        foreach (var candidate in Enum.GetValues<DocumentKind>())
            if (JsonNamingPolicy.CamelCase.ConvertName(candidate.ToString()) == value) { kind = candidate; return true; }
        kind = default;
        return false;
    }
}

public static class DocumentErrors
{
    public static readonly Error KindUnknown = Error.NotFound("Document.KindUnknown");
}

public sealed record GetDocumentTemplateQuery(string Kind) : IQuery<Result<DocumentTemplateDto>>;
public sealed record SaveDocumentTemplateCommand(string Kind, DocumentTemplate Template) : ICommand<Result>;
public sealed record ResetDocumentTemplateCommand(string Kind) : ICommand<Result>;

/// <summary>PDF of the template with sample content, for the edit screen.</summary>
public sealed record PreviewDocumentQuery(string Kind) : IQuery<Result<byte[]>>;

/// <summary>PDF of an evaluation (task 074), stored privately; returns a temporary link.</summary>
public sealed record EvaluationPdfCommand(Guid EvaluationId) : ICommand<Result<string>>;

/// <summary>Attendance report as PDF (task 062).</summary>
public sealed record AttendanceReportPdfQuery(DateOnly From, DateOnly To, Guid? ClassGroupId) : IQuery<Result<byte[]>>;

/// <param name="Customized">The tenant saved its own version.</param>
public sealed record DocumentTemplateDto(DocumentTemplate Template, DocumentTemplate Default, bool Customized);

internal sealed class GetDocumentTemplateHandler(IDocumentTemplateStore store)
    : IQueryHandler<GetDocumentTemplateQuery, Result<DocumentTemplateDto>>
{
    public async ValueTask<Result<DocumentTemplateDto>> Handle(GetDocumentTemplateQuery query, CancellationToken ct)
    {
        if (!DocumentService.TryParseKind(query.Kind, out var kind)) return Result.Failure<DocumentTemplateDto>(DocumentErrors.KindUnknown);
        var saved = await store.GetAsync(kind, ct);
        return Result.Success(new DocumentTemplateDto(saved ?? DocumentTemplate.DefaultFor(kind), DocumentTemplate.DefaultFor(kind), saved is not null));
    }
}

internal sealed class SaveDocumentTemplateHandler(IDocumentTemplateStore store) : ICommandHandler<SaveDocumentTemplateCommand, Result>
{
    public async ValueTask<Result> Handle(SaveDocumentTemplateCommand command, CancellationToken ct)
    {
        if (!DocumentService.TryParseKind(command.Kind, out var kind)) return Result.Failure(DocumentErrors.KindUnknown);
        var valid = command.Template.Validate();
        if (valid.IsFailure) return valid;
        await store.SaveAsync(kind, command.Template, ct);
        return Result.Success();
    }
}

internal sealed class ResetDocumentTemplateHandler(IDocumentTemplateStore store) : ICommandHandler<ResetDocumentTemplateCommand, Result>
{
    public async ValueTask<Result> Handle(ResetDocumentTemplateCommand command, CancellationToken ct)
    {
        if (!DocumentService.TryParseKind(command.Kind, out var kind)) return Result.Failure(DocumentErrors.KindUnknown);
        await store.ResetAsync(kind, ct);
        return Result.Success();
    }
}

internal sealed class PreviewDocumentHandler(DocumentService documents, IBrandingQueries branding)
    : IQueryHandler<PreviewDocumentQuery, Result<byte[]>>
{
    public async ValueTask<Result<byte[]>> Handle(PreviewDocumentQuery query, CancellationToken ct)
    {
        if (!DocumentService.TryParseKind(query.Kind, out var kind)) return Result.Failure<byte[]>(DocumentErrors.KindUnknown);
        var v = await branding.GetVocabularyAsync(ct);
        var sample = new DocumentContent("", v.Render("{Term:student}: Nome de exemplo"),
            [new(v.Render("{Term:level}"), "Exemplo"), new("Data", DateTime.Today.ToString("d", CultureInfo.GetCultureInfo("pt-BR")))],
            [new("Exemplo", ["Item", "Valor"], [["Linha 1", "10"], ["Linha 2", "20"]])], "Texto de exemplo.");
        return Result.Success(await documents.RenderAsync(kind, sample, ct));
    }
}

internal sealed class EvaluationPdfHandler(
    EvaluationAccess access, IEvaluationQueries queries, DocumentService documents, IBrandingQueries branding, IFileStorage storage,
    IFileLinks links, ITenantContext tenant) : ICommandHandler<EvaluationPdfCommand, Result<string>>
{
    public async ValueTask<Result<string>> Handle(EvaluationPdfCommand command, CancellationToken ct)
    {
        var loaded = await access.LoadVisibleAsync(command.EvaluationId, ct);
        if (loaded.IsFailure) return Result.Failure<string>(loaded.Error);
        if (loaded.Value.Status is EvaluationStatus.Draft or EvaluationStatus.Rejected)
            return Result.Failure<string>(EvaluationErrors.InvalidTransition);

        var e = (await queries.GetAsync(command.EvaluationId, ct))!;
        var v = await branding.GetVocabularyAsync(ct);
        string Label(IEnumerable<GradeOption> options, string? key) => options.FirstOrDefault(o => o.Key == key)?.Label ?? "—";

        var content = new DocumentContent(
            "",
            $"{e.StudentName} · {e.PeriodName}",
            [
                new(v.Render("{Term:level}"), e.LevelName ?? v.Render("Sem {term:level}")),
                new("Avaliador", e.EvaluatorName ?? "—"),
                new("Frequência", $"{e.Attended} de {e.Lessons} ({e.AttendancePoints} pontos)"),
                new("Total", $"{e.TotalPoints} de {e.MaxPoints} pontos ({e.Percent}%)"),
                new("Fase", $"{e.Phase} de {e.TopPhase}")
            ],
            [
                new(v.Render("{Terms:competency}"), [v.Render("{Term:competency}"), "Resultado", "Pontos"],
                    e.Competencies.Select(c => (IReadOnlyList<string>)[c.Name, Label(e.Model.CompetencyGrades, c.Grade), c.Points.ToString()]).ToList()),
                new("Atitudes", ["Atitude", "Resultado", "Pontos"],
                    e.Attitudes.Select(a => (IReadOnlyList<string>)[a.Name, Label(e.Model.AttitudeOptions, a.Option), a.Points.ToString()]).ToList())
            ],
            e.Notes,
            Landscape: true);

        var pdf = await documents.RenderAsync(DocumentKind.Evaluation, content, ct);
        var path = $"{tenant.TenantId}/evaluations/{e.Id}.pdf";
        await storage.SaveAsync(path, new MemoryStream(pdf), "application/pdf", ct);
        return Result.Success(links.Create(path, TimeSpan.FromMinutes(10)));
    }
}

internal sealed class AttendanceReportPdfHandler(IAttendanceQueries queries, DocumentService documents, IBrandingQueries branding)
    : IQueryHandler<AttendanceReportPdfQuery, Result<byte[]>>
{
    public async ValueTask<Result<byte[]>> Handle(AttendanceReportPdfQuery query, CancellationToken ct)
    {
        if (query.To < query.From) return Result.Failure<byte[]>(Domain.Attendance.AttendanceErrors.RangeInvalid);
        var report = await queries.ReportAsync(query.From, query.To, query.ClassGroupId, ct);
        var v = await branding.GetVocabularyAsync(ct);
        static string Pct(double? rate) => rate is null ? "—" : $"{Math.Round(rate.Value * 100)}%";
        var culture = CultureInfo.GetCultureInfo("pt-BR");

        var content = new DocumentContent("", $"{query.From.ToString("d", culture)} a {query.To.ToString("d", culture)}", [],
            [
                new(v.Render("Por {term:classGroup}"), [v.Render("{Term:classGroup}"), v.Render("{Terms:lesson}"), "Frequência"],
                    report.Classes.Select(c => (IReadOnlyList<string>)[c.ClassName, c.Lessons.ToString(), Pct(c.Rate)]).ToList()),
                new(v.Render("Por {term:student}"), [v.Render("{Term:student}"), v.Render("{Term:classGroup}"), "Presenças", "Faltas", "Frequência", "Faltas seguidas"],
                    report.Students.Select(s => (IReadOnlyList<string>)[s.FullName, s.ClassName, s.Present.ToString(), s.Absent.ToString(),
                        Pct(s.Rate), s.ConsecutiveAbsences.ToString()]).ToList())
            ], null, Landscape: true);
        return Result.Success(await documents.RenderAsync(DocumentKind.AttendanceReport, content, ct));
    }
}
