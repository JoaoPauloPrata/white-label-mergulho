using System.Globalization;
using System.Text;
using AzuliaWhiteLabel.Application.Classes;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Notifications;
using AzuliaWhiteLabel.Application.Reports;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Classes;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Notifications;
using AzuliaWhiteLabel.Domain.Students;
using Mediator;

namespace AzuliaWhiteLabel.Application.Students;

/// <summary>Reads the first sheet of a .xlsx or a .csv into rows of text (the first row is the header).</summary>
public interface ISpreadsheetReader
{
    /// <summary>Null when the format is not supported or the file cannot be read.</summary>
    IReadOnlyList<IReadOnlyList<string>>? Read(Stream content, string fileName);
}

/// <summary>Bulk side of the import (049) and the bulk removal (050): one statement per table, never row by row.</summary>
public interface IStudentImportStore
{
    Task<IReadOnlyList<ExistingStudent>> StudentsAsync(CancellationToken ct);
    Task<IReadOnlyList<ImportClass>> ClassesAsync(CancellationToken ct);
    Task InsertAsync(IReadOnlyList<Student> students, IReadOnlyList<Enrollment> enrollments, CancellationToken ct);

    /// <summary>Ends the active enrollments, moves the students to the inactive holding class and deactivates them.</summary>
    Task<int> DeactivateAsync(IReadOnlyList<Guid> studentIds, Guid? inactiveClassId, DateTimeOffset now, CancellationToken ct);
}

public sealed record ExistingStudent(Guid Id, string FullName, DateOnly? BirthDate, bool IsActive);

public sealed record ImportClass(Guid Id, string Name, Guid? LevelId, int? Capacity, int Enrolled, string? HoldingKind);

/// <param name="Action">create, unchanged, ignore (import); remove, notFound, ignore (removal).</param>
/// <param name="Reason">Code of the reason (the screen shows the text): nameMissing, guardianMissing, dateInvalid,
/// genderInvalid, phoneInvalid, emailInvalid, classNotFound, classFull, duplicateInFile, ambiguous, alreadyInactive.</param>
public sealed record ImportRowDto(int Line, string Name, string Action, string? Reason);

public sealed record ImportResultDto(bool Applied, int Total, IReadOnlyDictionary<string, int> Counts, IReadOnlyList<ImportRowDto> Rows);

public static class ImportErrors
{
    public static readonly Error FileInvalid = Error.Validation("Import.FileInvalid");
    public static readonly Error TooManyRows = Error.Validation("Import.TooManyRows");
    public static readonly Error ColumnsMissing = Error.Validation("Import.ColumnsMissing");
}

/// <summary>Import of students (049). Without <paramref name="Apply"/> it only classifies the rows (dry run).</summary>
public sealed record ImportStudentsCommand(Stream File, string FileName, bool Apply) : ICommand<Result<ImportResultDto>>;

/// <summary>Bulk removal (050): rows with action "excluir" are sent to the inactive class. Managers and admins only.</summary>
public sealed record RemoveStudentsCommand(Stream File, string FileName, bool Apply) : ICommand<Result<ImportResultDto>>;

/// <summary>Template of the import, with the expected columns and one example row.</summary>
public sealed record GetImportTemplateQuery : IQuery<Result<byte[]>>;

internal static class ImportSheet
{
    public const int MaxRows = 5000;

    public static readonly string[] Columns = ["nome", "nascimento", "sexo", "responsavel", "telefone", "email", "turma", "atendimento_especial", "acao"];

    public static string Key(string value)
    {
        var text = value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder();
        foreach (var c in text)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(c == ' ' ? '_' : c);
        return builder.ToString();
    }

    /// <summary>Rows as column → value, with the spreadsheet line number (header is line 1).</summary>
    public static Result<List<(int Line, Dictionary<string, string> Values)>> Parse(ISpreadsheetReader reader, Stream file, string fileName, params string[] required)
    {
        var rows = reader.Read(file, fileName);
        if (rows is null || rows.Count == 0) return Result.Failure<List<(int, Dictionary<string, string>)>>(ImportErrors.FileInvalid);
        if (rows.Count - 1 > MaxRows) return Result.Failure<List<(int, Dictionary<string, string>)>>(ImportErrors.TooManyRows);
        var header = rows[0].Select(Key).ToList();
        if (required.Any(r => !header.Contains(r))) return Result.Failure<List<(int, Dictionary<string, string>)>>(ImportErrors.ColumnsMissing);

        var result = new List<(int, Dictionary<string, string>)>();
        for (var i = 1; i < rows.Count; i++)
        {
            if (rows[i].All(string.IsNullOrWhiteSpace)) continue;
            var values = new Dictionary<string, string>();
            for (var c = 0; c < header.Count && c < rows[i].Count; c++) values[header[c]] = rows[i][c].Trim();
            result.Add((i + 1, values));
        }
        return Result.Success(result);
    }

    public static string Get(Dictionary<string, string> row, string key) => row.TryGetValue(key, out var v) ? v : "";

    public static bool TryDate(string value, out DateOnly? date)
    {
        date = null;
        if (string.IsNullOrWhiteSpace(value)) return true;
        if (DateOnly.TryParseExact(value, ["dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
        {
            date = d;
            return true;
        }
        return false;
    }

    public static string? Gender(string value) => Key(value) switch
    {
        "" => null,
        "f" or "feminino" or "female" => "female",
        "m" or "masculino" or "male" => "male",
        "outro" or "other" => "other",
        _ => "?"
    };

    public static string Identity(string name, DateOnly? birth) => $"{Key(name)}|{birth:yyyy-MM-dd}";

    public static ImportResultDto Summary(bool applied, IReadOnlyList<ImportRowDto> rows)
        => new(applied, rows.Count, rows.GroupBy(r => r.Action).ToDictionary(g => g.Key, g => g.Count()), rows);
}

internal sealed class ImportStudentsHandler(
    ISpreadsheetReader reader, IStudentImportStore store, ISchoolScope scope, ITenantContext tenant, INotifier notifier,
    INotificationRecipients recipients, TimeProvider clock) : ICommandHandler<ImportStudentsCommand, Result<ImportResultDto>>
{
    public async ValueTask<Result<ImportResultDto>> Handle(ImportStudentsCommand command, CancellationToken ct)
    {
        var parsed = ImportSheet.Parse(reader, command.File, command.FileName, "nome", "responsavel");
        if (parsed.IsFailure) return Result.Failure<ImportResultDto>(parsed.Error);

        var existing = (await store.StudentsAsync(ct)).Select(s => ImportSheet.Identity(s.FullName, s.BirthDate)).ToHashSet();
        var classes = await store.ClassesAsync(ct);
        var pending = classes.FirstOrDefault(c => c.HoldingKind == "pending_distribution");
        var load = classes.ToDictionary(c => c.Id, c => c.Enrolled);
        var seen = new HashSet<string>();
        var now = clock.GetUtcNow();
        var rows = new List<ImportRowDto>();
        var students = new List<Student>();
        var enrollments = new List<Enrollment>();

        foreach (var (line, row) in parsed.Value)
        {
            var name = ImportSheet.Get(row, "nome");
            ImportRowDto Ignore(string reason) => new(line, name, "ignore", reason);

            if (name.Length == 0) { rows.Add(Ignore("nameMissing")); continue; }
            if (ImportSheet.Get(row, "responsavel").Length == 0) { rows.Add(Ignore("guardianMissing")); continue; }
            if (!ImportSheet.TryDate(ImportSheet.Get(row, "nascimento"), out var birth)) { rows.Add(Ignore("dateInvalid")); continue; }
            var gender = ImportSheet.Gender(ImportSheet.Get(row, "sexo"));
            if (gender == "?") { rows.Add(Ignore("genderInvalid")); continue; }

            var identity = ImportSheet.Identity(name, birth);
            if (existing.Contains(identity)) { rows.Add(new ImportRowDto(line, name, "unchanged", null)); continue; }
            if (!seen.Add(identity)) { rows.Add(Ignore("duplicateInFile")); continue; }

            var className = ImportSheet.Get(row, "turma");
            var target = className.Length == 0
                ? pending
                : classes.FirstOrDefault(c => c.HoldingKind is null && ImportSheet.Key(c.Name) == ImportSheet.Key(className));
            if (target is null) { rows.Add(Ignore("classNotFound")); continue; }
            if (target.Capacity is { } capacity && load[target.Id] >= capacity) { rows.Add(Ignore("classFull")); continue; }

            var special = ImportSheet.Key(ImportSheet.Get(row, "atendimento_especial")) is "sim" or "s" or "x" or "true" or "1";
            var data = EnrollmentService.ToData(new StudentInput(name, birth, gender, target.HoldingKind is null ? target.LevelId : null,
                ImportSheet.Get(row, "responsavel"), NullIfEmpty(ImportSheet.Get(row, "telefone")), NullIfEmpty(ImportSheet.Get(row, "email")), special));
            if (data.IsFailure) { rows.Add(Ignore(ReasonOf(data.Error))); continue; }
            var student = Student.Create(tenant.TenantId, scope.SchoolId, data.Value, now);
            if (student.IsFailure) { rows.Add(Ignore(ReasonOf(student.Error))); continue; }

            load[target.Id]++;
            students.Add(student.Value);
            enrollments.Add(Enrollment.Start(tenant.TenantId, scope.SchoolId, student.Value.Id, target.Id, now));
            rows.Add(new ImportRowDto(line, name, "create", null));
        }

        if (command.Apply && students.Count > 0)
        {
            await store.InsertAsync(students, enrollments, ct);
            await notifier.NotifyAsync(scope.SchoolId, await recipients.ManagementAsync(scope.SchoolId, ct), NotificationType.StudentsImported,
                new Dictionary<string, string> { ["count"] = students.Count.ToString(CultureInfo.InvariantCulture) }, ct: ct);
        }
        return Result.Success(ImportSheet.Summary(command.Apply, rows));
    }

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

    private static string ReasonOf(Error error) => error.Code switch
    {
        "Student.NameInvalid" => "nameMissing",
        "Student.GuardianNameInvalid" => "guardianMissing",
        "Student.BirthDateInvalid" => "dateInvalid",
        "Phone.Invalid" => "phoneInvalid",
        "Email.Invalid" => "emailInvalid",
        _ => "invalid"
    };
}

internal sealed class RemoveStudentsHandler(
    ISpreadsheetReader reader, IStudentImportStore store, IClassGroupRepository groups, ISchoolScope scope, TimeProvider clock)
    : ICommandHandler<RemoveStudentsCommand, Result<ImportResultDto>>
{
    public async ValueTask<Result<ImportResultDto>> Handle(RemoveStudentsCommand command, CancellationToken ct)
    {
        if (scope.Role is not (Role.Manager or Role.TenantAdmin or Role.PlatformAdmin)) return Result.Failure<ImportResultDto>(AccessErrors.PermissionDenied);
        var parsed = ImportSheet.Parse(reader, command.File, command.FileName, "nome", "acao");
        if (parsed.IsFailure) return Result.Failure<ImportResultDto>(parsed.Error);

        var students = await store.StudentsAsync(ct);
        var rows = new List<ImportRowDto>();
        var ids = new HashSet<Guid>();
        foreach (var (line, row) in parsed.Value)
        {
            var name = ImportSheet.Get(row, "nome");
            if (ImportSheet.Key(ImportSheet.Get(row, "acao")) != "excluir") continue;
            if (!ImportSheet.TryDate(ImportSheet.Get(row, "nascimento"), out var birth)) { rows.Add(new(line, name, "ignore", "dateInvalid")); continue; }

            var matches = students.Where(s => ImportSheet.Key(s.FullName) == ImportSheet.Key(name) && (birth is null || s.BirthDate == birth)).ToList();
            if (matches.Count == 0) rows.Add(new(line, name, "notFound", null));
            else if (matches.Count > 1) rows.Add(new(line, name, "ignore", "ambiguous"));
            else if (!matches[0].IsActive) rows.Add(new(line, name, "ignore", "alreadyInactive"));
            else if (!ids.Add(matches[0].Id)) rows.Add(new(line, name, "ignore", "duplicateInFile"));
            else rows.Add(new(line, name, "remove", null));
        }

        if (command.Apply && ids.Count > 0)
        {
            var inactive = await groups.GetHoldingAsync(scope.SchoolId, HoldingKind.Inactive, ct);
            await store.DeactivateAsync(ids.ToList(), inactive?.Id, clock.GetUtcNow(), ct);
        }
        return Result.Success(ImportSheet.Summary(command.Apply, rows));
    }
}

internal sealed class GetImportTemplateHandler(ISpreadsheet spreadsheet) : IQueryHandler<GetImportTemplateQuery, Result<byte[]>>
{
    public ValueTask<Result<byte[]>> Handle(GetImportTemplateQuery query, CancellationToken ct)
        => ValueTask.FromResult(Result.Success(spreadsheet.Write("Alunos", ImportSheet.Columns,
            [["Ana Souza", "15/03/2015", "feminino", "Maria Souza", "11999998888", "maria@exemplo.com", "Turma da manhã", "não", ""]])));
}
