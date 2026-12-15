using System.Globalization;
using System.Security.Cryptography;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Content;
using AzuliaWhiteLabel.Application.Documents;
using AzuliaWhiteLabel.Application.Notifications;
using AzuliaWhiteLabel.Application.Profiles;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Notifications;
using Mediator;

namespace AzuliaWhiteLabel.Application.Certification;

public static class CertificationErrors
{
    public static readonly Error ModuleNotFound = Error.NotFound("Certification.ModuleNotFound");
    public static readonly Error ModuleInvalid = Error.Validation("Certification.ModuleInvalid");
    public static readonly Error ModuleLocked = Error.Conflict("Certification.ModuleLocked");
    public static readonly Error AnswersInvalid = Error.Validation("Certification.AnswersInvalid");
    public static readonly Error TrackNotCompleted = Error.Conflict("Certification.TrackNotCompleted");
    public static readonly Error ProfileIncomplete = Error.Conflict("Certification.ProfileIncomplete");
}

public sealed record CertificationLesson(string Title, string Kind, string Url);

/// <param name="Answer">Index of the right option. Only the server reads it.</param>
public sealed record CertificationQuestion(string Prompt, IReadOnlyList<string> Options, int Answer);

public sealed record CertificationModuleInput(
    string Title, string? Description, int WorkloadMinutes, int PassPercent, IReadOnlyList<CertificationLesson> Lessons,
    IReadOnlyList<CertificationQuestion> Quiz, bool IsPublished);

public sealed class CertificationModule
{
    public Guid Id { get; init; }
    public string Title { get; init; } = "";
    public string? Description { get; init; }
    public int WorkloadMinutes { get; init; }
    public int PassPercent { get; init; }
    public int OrderIndex { get; init; }
    public IReadOnlyList<CertificationLesson> Lessons { get; init; } = [];
    public IReadOnlyList<CertificationQuestion> Quiz { get; init; } = [];
    public bool IsPublished { get; init; }
}

public sealed record CertificateRow(Guid Id, string Code, int WorkloadMinutes, string FilePath, DateTimeOffset IssuedAt);

public interface ICertificationStore
{
    Task<IReadOnlyList<CertificationModule>> ModulesAsync(bool includeDrafts, CancellationToken ct);
    Task<CertificationModule?> GetAsync(Guid id, CancellationToken ct);
    Task SaveAsync(Guid id, CertificationModuleInput input, DateTimeOffset now, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
    Task MoveAsync(IReadOnlyList<Guid> order, CancellationToken ct);

    /// <summary>Modules the user passed at least once.</summary>
    Task<IReadOnlySet<Guid>> PassedAsync(Guid userId, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, int>> BestScoresAsync(Guid userId, CancellationToken ct);
    Task AddAttemptAsync(Guid moduleId, Guid userId, int score, bool passed, IReadOnlyList<int> answers, DateTimeOffset now, CancellationToken ct);

    Task<CertificateRow?> CertificateAsync(Guid userId, CancellationToken ct);
    Task AddCertificateAsync(Guid id, Guid userId, string code, string fullName, string cpf, int workload, string path, DateTimeOffset now, CancellationToken ct);
    Task<int> CertifiedCountAsync(CancellationToken ct);

    /// <summary>Members of the tenant who see the track (school staff, not licensees).</summary>
    Task<IReadOnlyList<Guid>> StaffAsync(CancellationToken ct);
    Task<IReadOnlyList<Guid>> TenantAdminsAsync(CancellationToken ct);
}

// --- DTOs for the staff: no answers.
public sealed record QuizQuestionDto(string Prompt, IReadOnlyList<string> Options);

/// <param name="Status">locked, available or completed.</param>
public sealed record TrackModuleDto(
    Guid Id, string Title, string? Description, int WorkloadMinutes, int PassPercent, string Status, int? BestScore,
    IReadOnlyList<CertificationLesson> Lessons, IReadOnlyList<QuizQuestionDto> Quiz);

public sealed record TrackDto(
    IReadOnlyList<TrackModuleDto> Modules, int Completed, int Percent, int WorkloadDoneMinutes, int WorkloadTotalMinutes,
    CertificateDto? Certificate, bool ProfileComplete);

public sealed record CertificateDto(string Code, DateTimeOffset IssuedAt, int WorkloadMinutes);

public sealed record QuizResultDto(int Score, bool Passed, int PassPercent);

public sealed record GetMyTrackQuery : IQuery<Result<TrackDto>>;
public sealed record SubmitQuizCommand(Guid ModuleId, IReadOnlyList<int> Answers) : ICommand<Result<QuizResultDto>>;
public sealed record IssueCertificateCommand : ICommand<Result<string>>;

// --- Management (with answers).
public sealed record ListCertificationModulesQuery : IQuery<Result<IReadOnlyList<CertificationModule>>>;
public sealed record SaveCertificationModuleCommand(Guid? Id, CertificationModuleInput Input) : ICommand<Result<Guid>>;
public sealed record DeleteCertificationModuleCommand(Guid Id) : ICommand<Result>;
public sealed record ReorderCertificationModulesCommand(IReadOnlyList<Guid> Order) : ICommand<Result>;

internal static class Track
{
    /// <summary>Published modules in order, each unlocked only when every earlier one is passed.</summary>
    public static IEnumerable<(CertificationModule Module, string Status)> Statuses(IReadOnlyList<CertificationModule> published, IReadOnlySet<Guid> passed)
    {
        var open = true;
        foreach (var module in published)
        {
            var done = passed.Contains(module.Id);
            yield return (module, done ? "completed" : open ? "available" : "locked");
            if (!done) open = false;
        }
    }
}

internal sealed class GetMyTrackHandler(ICertificationStore store, ICurrentUser user, IProfileRepository profiles)
    : IQueryHandler<GetMyTrackQuery, Result<TrackDto>>
{
    public async ValueTask<Result<TrackDto>> Handle(GetMyTrackQuery query, CancellationToken ct)
    {
        var modules = await store.ModulesAsync(includeDrafts: false, ct);
        var passed = await store.PassedAsync(user.UserId, ct);
        var scores = await store.BestScoresAsync(user.UserId, ct);
        var rows = Track.Statuses(modules, passed).Select(s => new TrackModuleDto(
            s.Module.Id, s.Module.Title, s.Module.Description, s.Module.WorkloadMinutes, s.Module.PassPercent, s.Status,
            scores.TryGetValue(s.Module.Id, out var best) ? best : null,
            s.Status == "locked" ? [] : s.Module.Lessons,
            s.Status == "locked" ? [] : s.Module.Quiz.Select(q => new QuizQuestionDto(q.Prompt, q.Options)).ToList())).ToList();

        var completed = rows.Count(r => r.Status == "completed");
        var certificate = await store.CertificateAsync(user.UserId, ct);
        var profile = await profiles.GetAsync(user.UserId, ct);
        return Result.Success(new TrackDto(rows, completed, rows.Count == 0 ? 0 : completed * 100 / rows.Count,
            rows.Where(r => r.Status == "completed").Sum(r => r.WorkloadMinutes), rows.Sum(r => r.WorkloadMinutes),
            certificate is null ? null : new CertificateDto(certificate.Code, certificate.IssuedAt, certificate.WorkloadMinutes),
            profile?.Cpf is not null));
    }
}

internal sealed class SubmitQuizHandler(ICertificationStore store, ICurrentUser user, INotifier notifier, IProfileRepository profiles, TimeProvider clock)
    : ICommandHandler<SubmitQuizCommand, Result<QuizResultDto>>
{
    public async ValueTask<Result<QuizResultDto>> Handle(SubmitQuizCommand command, CancellationToken ct)
    {
        var modules = await store.ModulesAsync(includeDrafts: false, ct);
        var passed = await store.PassedAsync(user.UserId, ct);
        var status = Track.Statuses(modules, passed).FirstOrDefault(s => s.Module.Id == command.ModuleId);
        if (status.Module is null) return Result.Failure<QuizResultDto>(CertificationErrors.ModuleNotFound);
        if (status.Status == "locked") return Result.Failure<QuizResultDto>(CertificationErrors.ModuleLocked);

        var quiz = status.Module.Quiz;
        if (command.Answers is null || command.Answers.Count != quiz.Count) return Result.Failure<QuizResultDto>(CertificationErrors.AnswersInvalid);
        var right = quiz.Where((q, i) => command.Answers[i] == q.Answer).Count();
        var score = quiz.Count == 0 ? 100 : right * 100 / quiz.Count;
        var ok = score >= status.Module.PassPercent;
        await store.AddAttemptAsync(status.Module.Id, user.UserId, score, ok, command.Answers, clock.GetUtcNow(), ct);

        if (ok && status.Status != "completed")
        {
            var name = (await profiles.GetAsync(user.UserId, ct))?.FullName ?? "";
            await notifier.NotifyAsync(null, await store.TenantAdminsAsync(ct), NotificationType.CertificationModuleCompleted,
                new Dictionary<string, string> { ["member"] = name, ["module"] = status.Module.Title }, ct: ct);
        }
        return Result.Success(new QuizResultDto(score, ok, status.Module.PassPercent));
    }
}

internal sealed class IssueCertificateHandler(
    ICertificationStore store, ICurrentUser user, IProfileRepository profiles, DocumentService documents, IFileStorage storage,
    IFileLinks links, ITenantContext tenant, INotifier notifier, TimeProvider clock) : ICommandHandler<IssueCertificateCommand, Result<string>>
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public async ValueTask<Result<string>> Handle(IssueCertificateCommand command, CancellationToken ct)
    {
        // Downloading again never issues again.
        if (await store.CertificateAsync(user.UserId, ct) is { } existing)
            return Result.Success(links.Create(existing.FilePath, TimeSpan.FromMinutes(10)));

        var modules = await store.ModulesAsync(includeDrafts: false, ct);
        var passed = await store.PassedAsync(user.UserId, ct);
        if (modules.Count == 0 || modules.Any(m => !passed.Contains(m.Id))) return Result.Failure<string>(CertificationErrors.TrackNotCompleted);

        var profile = await profiles.GetAsync(user.UserId, ct);
        if (profile?.Cpf is null) return Result.Failure<string>(CertificationErrors.ProfileIncomplete);

        var id = Guid.CreateVersion7();
        var code = new string(RandomNumberGenerator.GetItems<char>(Alphabet, 12));
        var workload = modules.Sum(m => m.WorkloadMinutes);
        var now = clock.GetUtcNow();
        var cpf = profile.Cpf.Value;
        var hours = (workload / 60.0).ToString("0.#", CultureInfo.GetCultureInfo("pt-BR"));

        var content = new DocumentContent("", null,
            [
                new("Nome", profile.FullName),
                new("CPF", $"{cpf[..3]}.{cpf[3..6]}.{cpf[6..9]}-{cpf[9..]}"),
                new("Carga horária", $"{hours} horas"),
                new("Data", now.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)),
                new("Código", code)
            ],
            [new("Módulos concluídos", ["Módulo", "Carga horária"],
                modules.Select(m => (IReadOnlyList<string>)[m.Title, $"{(m.WorkloadMinutes / 60.0).ToString("0.#", CultureInfo.GetCultureInfo("pt-BR"))} h"]).ToList())],
            $"Certificamos que {profile.FullName} concluiu a trilha de certificação, com carga horária de {hours} horas.",
            Landscape: true);

        var pdf = await documents.RenderAsync(DocumentKind.Certificate, content, ct);
        var path = $"{tenant.TenantId}/certificates/{id}.pdf";
        await storage.SaveAsync(path, new MemoryStream(pdf), "application/pdf", ct);
        await store.AddCertificateAsync(id, user.UserId, code, profile.FullName, cpf, workload, path, now, ct);

        await notifier.NotifyAsync(null, await store.TenantAdminsAsync(ct), NotificationType.CertificateIssued,
            new Dictionary<string, string> { ["member"] = profile.FullName }, ct: ct);
        return Result.Success(links.Create(path, TimeSpan.FromMinutes(10)));
    }
}

internal sealed class ListCertificationModulesHandler(ICertificationStore store)
    : IQueryHandler<ListCertificationModulesQuery, Result<IReadOnlyList<CertificationModule>>>
{
    public async ValueTask<Result<IReadOnlyList<CertificationModule>>> Handle(ListCertificationModulesQuery query, CancellationToken ct)
        => Result.Success(await store.ModulesAsync(includeDrafts: true, ct));
}

internal sealed class SaveCertificationModuleHandler(ICertificationStore store, INotifier notifier, TimeProvider clock)
    : ICommandHandler<SaveCertificationModuleCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(SaveCertificationModuleCommand command, CancellationToken ct)
    {
        var input = command.Input with { Title = command.Input.Title?.Trim() ?? "" };
        if (!IsValid(input)) return Result.Failure<Guid>(CertificationErrors.ModuleInvalid);

        CertificationModule? existing = null;
        if (command.Id is { } id && (existing = await store.GetAsync(id, ct)) is null) return Result.Failure<Guid>(CertificationErrors.ModuleNotFound);

        var moduleId = command.Id ?? Guid.CreateVersion7();
        await store.SaveAsync(moduleId, input, clock.GetUtcNow(), ct);
        if (input.IsPublished && existing?.IsPublished != true)
            await notifier.NotifyAsync(null, await store.StaffAsync(ct), NotificationType.CertificationModulePublished,
                new Dictionary<string, string> { ["module"] = input.Title }, dedupKey: $"certification-published:{moduleId}", ct: ct);
        return Result.Success(moduleId);
    }

    private static bool IsValid(CertificationModuleInput input)
        => input.Title.Length is > 0 and <= 160 && input.Description is not { Length: > 2000 }
           && input.WorkloadMinutes is >= 0 and <= 100000 && input.PassPercent is >= 1 and <= 100
           && input.Lessons is { Count: <= 50 } && input.Quiz is { Count: <= 50 }
           && input.Lessons.All(l => l.Title is { Length: > 0 and <= 160 } && l.Kind is "video" or "pdf" && ContentRules.IsHttpsUrl(l.Url))
           && input.Quiz.All(q => q.Prompt is { Length: > 0 and <= 500 } && q.Options is { Count: >= 2 and <= 6 }
                                  && q.Options.All(o => o is { Length: > 0 and <= 300 }) && q.Answer >= 0 && q.Answer < q.Options.Count)
           && (!input.IsPublished || input.Quiz.Count > 0);
}

internal sealed class DeleteCertificationModuleHandler(ICertificationStore store) : ICommandHandler<DeleteCertificationModuleCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteCertificationModuleCommand command, CancellationToken ct)
    {
        if (await store.GetAsync(command.Id, ct) is null) return Result.Failure(CertificationErrors.ModuleNotFound);
        await store.DeleteAsync(command.Id, ct);
        return Result.Success();
    }
}

internal sealed class ReorderCertificationModulesHandler(ICertificationStore store) : ICommandHandler<ReorderCertificationModulesCommand, Result>
{
    public async ValueTask<Result> Handle(ReorderCertificationModulesCommand command, CancellationToken ct)
    {
        var ids = (await store.ModulesAsync(includeDrafts: true, ct)).Select(m => m.Id).ToHashSet();
        if (command.Order is null || command.Order.Count != ids.Count || !command.Order.ToHashSet().SetEquals(ids))
            return Result.Failure(CertificationErrors.ModuleInvalid);
        await store.MoveAsync(command.Order, ct);
        return Result.Success();
    }
}
