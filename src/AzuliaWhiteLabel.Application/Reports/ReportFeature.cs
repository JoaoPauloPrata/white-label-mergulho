using System.Globalization;
using AzuliaWhiteLabel.Application.Branding;
using AzuliaWhiteLabel.Application.Documents;
using AzuliaWhiteLabel.Domain.Attendance;
using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Reports;

/// <summary>Spreadsheet output (task 051); the reading side is used by the import (049).</summary>
public interface ISpreadsheet
{
    byte[] Write(string sheet, IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<string>> rows);
}

/// <summary>Report data of the active school, inside the class visibility of the user (teachers: own classes).</summary>
public interface IReportQueries
{
    Task<IReadOnlyList<ProgressionRow>> ProgressionsAsync(DateOnly from, DateOnly to, CancellationToken ct);
    Task<IReadOnlyList<ActiveStudentRow>> ActiveStudentsAsync(CancellationToken ct);
    Task<IReadOnlyList<InactiveStudentRow>> InactiveStudentsAsync(DateOnly from, DateOnly to, CancellationToken ct);
}

public sealed record ProgressionRow(string StudentName, string? FromLevel, string? ToLevel, DateTimeOffset ChangedAt, string? ChangedBy);
public sealed record ActiveStudentRow(string FullName, DateOnly? BirthDate, string? LevelName, string? Classes);
public sealed record InactiveStudentRow(string FullName, DateOnly? BirthDate, string? LevelName, DateTimeOffset InactiveSince, string? LastClass);

public sealed record ReportFile(byte[] Content, string ContentType, string FileName);

public sealed record LevelProgressionsReportQuery(DateOnly From, DateOnly To) : IQuery<Result<ReportFile>>;
public sealed record ActiveStudentsReportQuery : IQuery<Result<ReportFile>>;
public sealed record InactiveStudentsReportQuery(DateOnly From, DateOnly To) : IQuery<Result<ReportFile>>;

internal static class ReportText
{
    public static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Date(DateOnly? date) => date?.ToString("dd/MM/yyyy", PtBr) ?? "—";

    public static string Date(DateTimeOffset date) => date.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy", PtBr);

    public static string Range(DateOnly from, DateOnly to) => $"{Date(from)} a {Date(to)}";
}

internal sealed class LevelProgressionsReportHandler(IReportQueries queries, DocumentService documents, IBrandingQueries branding)
    : IQueryHandler<LevelProgressionsReportQuery, Result<ReportFile>>
{
    public async ValueTask<Result<ReportFile>> Handle(LevelProgressionsReportQuery query, CancellationToken ct)
    {
        if (query.To < query.From) return Result.Failure<ReportFile>(AttendanceErrors.RangeInvalid);
        var v = await branding.GetVocabularyAsync(ct);
        var rows = await queries.ProgressionsAsync(query.From, query.To, ct);
        var content = new DocumentContent(v.Render("Progressões de {term:level}"), ReportText.Range(query.From, query.To),
            [new("Total", rows.Count.ToString(ReportText.PtBr))],
            [new(v.Render("Mudanças de {term:level}"), [v.Render("{Term:student}"), "De", "Para", "Data", "Por"],
                rows.Select(r => (IReadOnlyList<string>)[r.StudentName, r.FromLevel ?? "—", r.ToLevel ?? "—", ReportText.Date(r.ChangedAt), r.ChangedBy ?? "—"]).ToList())],
            null, Landscape: true);
        return Result.Success(new ReportFile(await documents.RenderAsync(DocumentKind.Report, content, ct), "application/pdf",
            $"progressoes-{query.From:yyyy-MM-dd}-{query.To:yyyy-MM-dd}.pdf"));
    }
}

internal sealed class ActiveStudentsReportHandler(IReportQueries queries, DocumentService documents, IBrandingQueries branding)
    : IQueryHandler<ActiveStudentsReportQuery, Result<ReportFile>>
{
    public async ValueTask<Result<ReportFile>> Handle(ActiveStudentsReportQuery query, CancellationToken ct)
    {
        var v = await branding.GetVocabularyAsync(ct);
        var rows = await queries.ActiveStudentsAsync(ct);
        var content = new DocumentContent(v.Render("{Terms:student} ativ{g:student|os|as}"), null,
            [new("Total", rows.Count.ToString(ReportText.PtBr))],
            [new(v.Render("{Terms:student}"), ["Nome", "Nascimento", v.Render("{Term:level}"), v.Render("{Terms:classGroup}")],
                rows.Select(r => (IReadOnlyList<string>)[r.FullName, ReportText.Date(r.BirthDate), r.LevelName ?? "—", r.Classes ?? "—"]).ToList())],
            null, Landscape: true);
        return Result.Success(new ReportFile(await documents.RenderAsync(DocumentKind.Report, content, ct), "application/pdf", "alunos-ativos.pdf"));
    }
}

internal sealed class InactiveStudentsReportHandler(IReportQueries queries, ISpreadsheet spreadsheet, IBrandingQueries branding)
    : IQueryHandler<InactiveStudentsReportQuery, Result<ReportFile>>
{
    public async ValueTask<Result<ReportFile>> Handle(InactiveStudentsReportQuery query, CancellationToken ct)
    {
        if (query.To < query.From) return Result.Failure<ReportFile>(AttendanceErrors.RangeInvalid);
        var v = await branding.GetVocabularyAsync(ct);
        var rows = await queries.InactiveStudentsAsync(query.From, query.To, ct);
        var file = spreadsheet.Write(v.Render("{Terms:student} excluíd{g:student|os|as}"),
            ["Nome", "Nascimento", v.Render("{Term:level}"), "Inativo desde", v.Render("Última {term:classGroup}")],
            rows.Select(r => (IReadOnlyList<string>)[r.FullName, ReportText.Date(r.BirthDate), r.LevelName ?? "", ReportText.Date(r.InactiveSince), r.LastClass ?? ""]).ToList());
        return Result.Success(new ReportFile(file, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"excluidos-{query.From:yyyy-MM-dd}-{query.To:yyyy-MM-dd}.xlsx"));
    }
}
