using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using AzuliaWhiteLabel.Application.Integrations;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Integrations;
using Microsoft.Extensions.Logging;

namespace AzuliaWhiteLabel.Infrastructure.Integrations.Pacto;

/// <summary>
/// Pacto connector (task 122), ported from the Azulia platform (<c>pacto-carga-inicial.functions.ts</c> and the
/// <c>pacto-reconciliacao</c> Edge Function, after the fixes FUNC-33 and FUNC-34). The credential is per school (the
/// Azulia SEG-14 had one platform key).
/// <list type="bullet">
///   <item><b>Auth:</b> Bearer with the school's secret key and the unit in the <c>empresaId</c> header.</item>
///   <item><b>Categories:</b> modalities of <c>/psec/modalidades/all</c> (the catalog that matched the class search in
///   production; <c>/gestao-turma/modalidades</c> came back empty for an academy).</item>
///   <item><b>Scope:</b> modality → <c>/gestao-turma/turmas/{modality}</c> → <c>/gestao-turmas/alunos</c> per class.
///   Make-up classes (<c>reposicao = "Sim"</c>) and enrollments in the class already ended do not count. Confirmed live
///   (2026-08-26): that endpoint returns <c>codigo</c>, <c>fimMatri</c> as dd/MM/yyyy and <c>reposicao</c> as text,
///   not what the official schema says.</item>
///   <item><b>Data:</b> <c>/psec/alunos</c>, paged, matched by <c>codigoCliente</c> (same field in both answers), the
///   enrollment number only as a fallback. The person id is <c>codigoCliente</c>: the enrollment number changes with
///   the contract.</item>
///   <item><b>Webhook:</b> not here. Its only use is the turnstile (task 126): the owner decided on 2026-09-30 that the
///   webhook never creates a student; only the reconciliation does.</item>
/// </list>
/// </summary>
internal sealed class PactoConnector(IHttpClientFactory httpClients, ILogger<PactoConnector> logger, TimeProvider clock) : IVendorConnector
{
    public const string HttpClientName = "vendor-pacto";
    public const string BaseUrl = "https://apigw.pactosolucoes.com.br/";
    public const int PageSize = 200;
    internal const int MaxPages = 50;
    internal const int MaxClasses = 300;

    /// <summary>Client situation codes that mean an active student (allowlist): AT. IN, VI (visitor), CA... are not.</summary>
    internal static readonly HashSet<string> ActiveSituations = new(StringComparer.Ordinal) { "at" };

    private static readonly TimeSpan Brazil = TimeSpan.FromHours(-3);

    internal TimeSpan RetryWait { get; init; } = TimeSpan.FromSeconds(30);

    public IntegrationVendor Vendor => IntegrationVendor.Pacto;

    public async Task<Result<VendorAccountInfo>> TestAsync(VendorCredential credential, CancellationToken ct)
    {
        var response = await Client(credential).GetAsync("psec/alunos?page=0&size=1", ct);
        if (response.IsFailure) return Result.Failure<VendorAccountInfo>(response.Error);
        // A Spring page carries totalElements; without it the test only proves the credential works.
        int? total = response.Value.ValueKind == JsonValueKind.Object && response.Value.TryGetProperty("totalElements", out var t)
                     && t.TryGetInt32(out var n) ? n : null;
        return Result.Success(new VendorAccountInfo(total, false, null));
    }

    public async Task<Result<IReadOnlyList<VendorCategory>>> ListCategoriesAsync(VendorCredential credential, CancellationToken ct)
    {
        var catalog = await Client(credential).ContentAsync<PactoModality>("psec/modalidades/all", ct);
        if (catalog.IsFailure) return Result.Failure<IReadOnlyList<VendorCategory>>(catalog.Error);
        return Result.Success<IReadOnlyList<VendorCategory>>(catalog.Value
            .Where(m => m.Id is > 0 && !string.IsNullOrWhiteSpace(m.Nome))
            .DistinctBy(m => m.Id)
            .Select(m => new VendorCategory(m.Id!.Value.ToString(CultureInfo.InvariantCulture), m.Nome!.Trim(), false))
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList());
    }

    public async Task<Result<IReadOnlyList<VendorStudent>>> ListStudentsAsync(
        VendorCredential credential, VendorListRequest request, CancellationToken ct)
    {
        var modalities = request.Categories.Select(c => long.TryParse(c, out var id) ? id : 0).ToList();
        if (modalities.Count == 0 || modalities.Contains(0)) return Result.Failure<IReadOnlyList<VendorStudent>>(IntegrationErrors.CategoryNotFound);

        var client = Client(credential);
        var classes = new HashSet<long>();
        foreach (var modality in modalities.Distinct())
        {
            var found = await client.ContentAsync<PactoClass>($"gestao-turma/turmas/{modality.ToString(CultureInfo.InvariantCulture)}", ct);
            if (found.IsFailure) return Result.Failure<IReadOnlyList<VendorStudent>>(found.Error);
            classes.UnionWith(found.Value.Where(c => c.Codigo is > 0).Select(c => c.Codigo!.Value));
            if (classes.Count > MaxClasses) return Result.Failure<IReadOnlyList<VendorStudent>>(IntegrationErrors.VendorTooLarge);
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(Brazil).DateTime);
        var scope = new Scope();
        var done = 0;
        foreach (var classId in classes)
        {
            request.Progress?.Report(new VendorProgress(done++, classes.Count));
            var filter = Uri.EscapeDataString(JsonSerializer.Serialize(new { turma = classId }));
            var members = await client.ContentAsync<PactoClassMember>($"gestao-turmas/alunos?filters={filter}", ct);
            if (members.IsFailure) return Result.Failure<IReadOnlyList<VendorStudent>>(members.Error);
            scope.Add(members.Value, today);
        }

        var students = new List<PactoStudent>();
        for (var page = 0; ; page++)
        {
            if (page == MaxPages) return Result.Failure<IReadOnlyList<VendorStudent>>(IntegrationErrors.VendorTooLarge);
            var items = await client.ContentAsync<PactoStudent>($"psec/alunos?page={page}&size={PageSize}", ct);
            if (items.IsFailure) return Result.Failure<IReadOnlyList<VendorStudent>>(items.Error);
            students.AddRange(items.Value);
            if (items.Value.Count < PageSize) break;
        }

        return Result.Success<IReadOnlyList<VendorStudent>>(students
            .Select(s => ToStudent(s, scope)).OfType<VendorStudent>().DistinctBy(s => s.ExternalPersonId).ToList());
    }

    private PactoClient Client(VendorCredential credential) => new(
        new VendorHttp(httpClients.CreateClient(HttpClientName), "Pacto", logger, clock) { RetryWait = RetryWait }, credential);

    // ── Mapping (pure) ───────────────────────────────────────────────────────

    /// <summary>Who is in the selected modalities: by client code (reliable) and by enrollment number (fallback).</summary>
    internal sealed class Scope
    {
        public HashSet<string> ClientCodes { get; } = [];
        public Dictionary<string, string?> CodeByEnrollment { get; } = [];

        public void Add(IEnumerable<PactoClassMember> members, DateOnly today)
        {
            foreach (var member in members)
            {
                if (VendorText.Normalize(member.Reposicao) == "sim") continue; // a make-up class does not define the category
                if (VendorText.Date(member.FimMatri) is { } end && end < today) continue; // enrollment in the class ended
                var code = VendorText.Clean(member.Codigo);
                var enrollment = VendorText.Clean(member.Matricula);
                if (code is not null) ClientCodes.Add(code);
                if (enrollment is not null && (code is not null || !CodeByEnrollment.ContainsKey(enrollment))) CodeByEnrollment[enrollment] = code;
            }
        }
    }

    internal static VendorStudent? ToStudent(PactoStudent student, Scope scope)
    {
        var code = VendorText.Clean(student.CodigoCliente);
        if (code is null || !scope.ClientCodes.Contains(code))
        {
            var enrollment = VendorText.Clean(student.MatriculaZW) ?? VendorText.Clean(student.CodigoExterno);
            if (enrollment is null || !scope.CodeByEnrollment.TryGetValue(enrollment, out var byEnrollment)) return null;
            code ??= byEnrollment;
        }
        if (code is null || string.IsNullOrWhiteSpace(student.Nome)) return null;

        return new VendorStudent(
            code, student.Nome.Trim(), VendorText.Date(student.DataNascimento),
            ActiveSituations.Contains(VendorText.Normalize(student.SituacaoAluno)), null,
            student.Fones?.Select(f => VendorText.Clean(f.Numero)).FirstOrDefault(p => p is not null),
            student.Emails?.Select(VendorText.Clean).FirstOrDefault(e => e is not null),
            VendorText.Gender(student.Sexo), null);
    }

    private sealed class PactoClient(VendorHttp http, VendorCredential credential)
    {
        private readonly AuthenticationHeaderValue _bearer = new("Bearer", credential["secretKey"]);

        public Task<Result<JsonElement>> GetAsync(string route, CancellationToken ct) => http.GetAsync(new Uri(BaseUrl + route), m =>
        {
            m.Headers.Authorization = _bearer;
            m.Headers.Add("empresaId", credential["companyId"]);
        }, ct);

        /// <summary>The zwBack envelopes bring <c>{content: [...]}</c>; a bare array is accepted too.</summary>
        public async Task<Result<List<T>>> ContentAsync<T>(string route, CancellationToken ct)
        {
            var response = await GetAsync(route, ct);
            if (response.IsFailure) return Result.Failure<List<T>>(response.Error);
            var root = response.Value;
            if (root.ValueKind == JsonValueKind.Object)
                root = root.TryGetProperty("content", out var content) ? content : default;
            return VendorHttp.Items<T>(root);
        }
    }
}

// Fields as the Pacto API really returns them (confirmed live where noted in the Azulia audit), all optional.

internal sealed record PactoModality(long? Id, [property: JsonConverter(typeof(FlexibleTextConverter))] string? Nome);

internal sealed record PactoClass(long? Codigo);

internal sealed record PactoClassMember(
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? Codigo,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? Matricula,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? Reposicao,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? FimMatri);

internal sealed record PactoPhone([property: JsonConverter(typeof(FlexibleTextConverter))] string? Numero);

internal sealed record PactoStudent(
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? CodigoCliente,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? MatriculaZW,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? CodigoExterno,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? Nome,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? DataNascimento,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? Sexo,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? SituacaoAluno,
    IReadOnlyList<string?>? Emails,
    IReadOnlyList<PactoPhone>? Fones);
