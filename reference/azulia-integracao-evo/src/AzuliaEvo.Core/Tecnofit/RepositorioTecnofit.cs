using System.Globalization;
using System.Text.Json;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Conciliacao;
using static AzuliaEvo.Core.Azulia.ClienteSupabase;

namespace AzuliaEvo.Core.Tecnofit;

/// <summary>
/// Tudo o que a integração Tecnofit lê e escreve no Azulia: as tabelas
/// <c>tecnofit_*</c> e <c>school_tecnofit_sync</c>, e as operações de aluno que ela
/// divide com a EVO.
/// </summary>
public interface IRepositorioTecnofit
{
    // ── configuração e cofre ─────────────────────────────────────────────────

    Task<Resultado<ConfigEscolaTecnofit?>> ObterConfigAsync(Guid schoolId, CancellationToken ct);

    /// <summary>UPDATE parcial em <c>school_tecnofit_sync</c>. Cria a linha antes, se não existir.</summary>
    Task<Resultado<Nada>> AtualizarConfigAsync(Guid schoolId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct);

    Task<Resultado<Nada>> GravarCredencialAsync(
        Guid schoolId, string apiKey, string apiSecret, long? companyId, string? companyName, CancellationToken ct);

    Task<Resultado<ParDeChaves>> ObterCredencialAsync(Guid schoolId, CancellationToken ct);

    // ── log da catraca ───────────────────────────────────────────────────────

    /// <summary>Grava o evento (e o corpo bruto, se houver). Chave de passagem repetida: devolve <c>false</c>.</summary>
    Task<Resultado<bool>> RegistrarEventoAsync(EventoTecnofit evento, JsonElement? corpo, CancellationToken ct);

    Task<Resultado<bool>> PassagemJaRegistradaAsync(Guid schoolId, string chave, CancellationToken ct);

    Task<Resultado<List<EventoTecnofit>>> ListarEventosAsync(Guid schoolId, int limite, CancellationToken ct);

    // ── rodadas ──────────────────────────────────────────────────────────────

    Task<Resultado<Guid>> AbrirRodadaAsync(Guid schoolId, string tipo, Guid? criadoPor, CancellationToken ct);

    Task<Resultado<Nada>> FecharRodadaAsync(Guid rodadaId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct);

    Task<Resultado<List<RodadaTecnofit>>> ListarRodadasAsync(Guid schoolId, int limite, CancellationToken ct);

    /// <summary>Uma rodada, com o plano — sempre da escola informada.</summary>
    Task<Resultado<RodadaTecnofit?>> ObterRodadaAsync(Guid schoolId, Guid rodadaId, CancellationToken ct);

    // ── identidade ───────────────────────────────────────────────────────────

    /// <summary>id do cliente na Tecnofit → students.id.</summary>
    Task<Resultado<Dictionary<long, Guid>>> CarregarMapaAsync(Guid schoolId, CancellationToken ct);

    Task<Resultado<Nada>> GravarVinculoAsync(Guid schoolId, long idCliente, Guid studentId, long? idContrato, CancellationToken ct);

    // ── varreduras dos workers ───────────────────────────────────────────────

    /// <summary>Escolas com conciliação ligada, credencial, sem pausa, vendor Tecnofit e ativas.</summary>
    Task<Resultado<List<ConfigEscolaTecnofit>>> ListarParaReconciliacaoAsync(CancellationToken ct);

    /// <summary>Escolas com catraca ligada, credencial, vendor Tecnofit e ativas.</summary>
    Task<Resultado<List<ConfigEscolaTecnofit>>> ListarParaPollingAsync(CancellationToken ct);

    // ── alunos (as mesmas operações da EVO, com o nome da Tecnofit) ──────────

    Task<Resultado<List<AlunoLocal>>> CarregarAlunosAsync(Guid schoolId, CancellationToken ct);

    Task<Resultado<int>> ContarAlunosAtivosAsync(Guid schoolId, CancellationToken ct);

    Task<Resultado<TurmasDeEspera>> ObterTurmasDeEsperaAsync(Guid schoolId, CancellationToken ct);

    Task<Resultado<Guid>> CriarAlunoAsync(Guid schoolId, AlunoACriar novo, Guid turmaRetencao, CancellationToken ct);

    Task<Resultado<Nada>> DesativarAlunoAsync(Guid schoolId, Guid studentId, Guid turmaInativos, CancellationToken ct);

    /// <summary>Pelo mapa e depois por <c>external_id</c>. Nunca cria.</summary>
    Task<Resultado<AlunoDaCatraca?>> ResolverAlunoAsync(Guid schoolId, long idCliente, CancellationToken ct);

    /// <summary><c>register_turnstile_attendance</c> com <c>p_source = 'tecnofit_turnstile'</c>.</summary>
    Task<Resultado<JsonElement>> RegistrarPresencaAsync(Guid schoolId, Guid studentId, DateOnly data, TimeOnly hora, object detalhe, CancellationToken ct);

    Task NotificarChegadaAsync(Guid schoolId, int quantidade, CancellationToken ct);

    Task NotificarPausaAsync(Guid schoolId, string nomeEscola, string motivo, CancellationToken ct);
}

/// <summary>
/// Leitura e escrita no Supabase do Azulia, com <c>service_role</c>.
/// </summary>
/// <remarks>
/// <b>Toda consulta filtra por <c>school_id</c>.</b> A service role ignora o RLS, então
/// a fronteira entre escolas é feita aqui, à mão — como no repositório da EVO, de
/// quem as operações de aluno são emprestadas sem cópia.
/// </remarks>
public sealed class RepositorioTecnofit(ClienteSupabase sb, RepositorioAzulia azulia) : IRepositorioTecnofit
{
    internal static readonly Fornecedor Tecnofit = new(
        Nome: "Tecnofit",
        OrigemPresenca: "tecnofit_turnstile",
        OrigemNotificacao: "tecnofit_reconciliacao",
        ResponsavelPadrao: "Responsável não informado (Tecnofit)",
        TelefonePadrao: "Não informado (Tecnofit)",
        EmailPadrao: "nao-informado@tecnofit.importado",
        TabelaMapa: "tecnofit_student_map",
        ColunaIdMapa: "tecnofit_customer_id");

    // ── school_tecnofit_sync ──────────────────────────────────────────────────

    public Task<Resultado<ConfigEscolaTecnofit?>> ObterConfigAsync(Guid schoolId, CancellationToken ct) =>
        sb.PrimeiroAsync<ConfigEscolaTecnofit>($"school_tecnofit_sync?school_id=eq.{V(schoolId)}&select=*", ct);

    public async Task<Resultado<Nada>> AtualizarConfigAsync(
        Guid schoolId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct)
    {
        var corpo = new Dictionary<string, object?>(campos)
        {
            ["school_id"] = schoolId,
            ["updated_at"] = DateTimeOffset.UtcNow,
        };

        var r = await sb.InserirAsync<JsonElement>("school_tecnofit_sync", corpo, ct, onConflict: "school_id", mesclarDuplicado: true);
        return r.Ok ? Resultado.Ok() : Resultado.Falha(r.Erro);
    }

    public async Task<Resultado<Nada>> GravarCredencialAsync(
        Guid schoolId, string apiKey, string apiSecret, long? companyId, string? companyName, CancellationToken ct)
    {
        var r = await sb.RpcAsync(
            "tecnofit_set_credential",
            new Dictionary<string, object?>
            {
                ["p_school_id"] = schoolId,
                ["p_api_key"] = apiKey,
                ["p_api_secret"] = apiSecret,
                ["p_company_id"] = companyId,
                ["p_company_name"] = companyName,
            },
            ct);

        return r.Ok ? Resultado.Ok() : Resultado.Falha("cofre: " + r.Erro);
    }

    public async Task<Resultado<ParDeChaves>> ObterCredencialAsync(Guid schoolId, CancellationToken ct)
    {
        var r = await sb.RpcAsync("tecnofit_get_credential", new Dictionary<string, object?> { ["p_school_id"] = schoolId }, ct);
        if (!r.Ok)
        {
            return Resultado<ParDeChaves>.Falha("cofre: " + r.Erro);
        }

        // O cofre guarda um JSON {"api_key": …, "api_secret": …}; a RPC devolve o texto.
        if (r.Valor.ValueKind == JsonValueKind.String && r.Valor.GetString() is { Length: > 0 } texto)
        {
            try
            {
                using var doc = JsonDocument.Parse(texto);
                if (doc.RootElement.TryGetProperty("api_key", out var k) && k.GetString() is { Length: > 0 } chave &&
                    doc.RootElement.TryGetProperty("api_secret", out var s) && s.GetString() is { Length: > 0 } segredo)
                {
                    return new ParDeChaves(chave, segredo);
                }
            }
            catch (JsonException)
            {
                // cai na falha abaixo — sem ecoar o conteúdo do cofre
            }
        }

        return Resultado<ParDeChaves>.Falha("chave da Tecnofit não encontrada no cofre — cadastre a credencial");
    }

    // ── tecnofit_turnstile_events ─────────────────────────────────────────────

    public async Task<Resultado<bool>> RegistrarEventoAsync(EventoTecnofit evento, JsonElement? corpo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(evento);

        var linha = new Dictionary<string, object?>
        {
            ["school_id"] = evento.SchoolId,
            ["origin"] = evento.Origin,
            ["event_type"] = Cortar(evento.EventType, 120),
            ["external_id"] = evento.ExternalId,
            ["student_name"] = Cortar(evento.StudentName, 200),
            ["student_id"] = evento.StudentId,
            ["status"] = evento.Status,
            ["detail"] = Cortar(evento.Detail, 1000),
            ["entry_key"] = evento.EntryKey,
        };

        var r = await sb.InserirAsync<EventoTecnofit>(
            "tecnofit_turnstile_events", linha, ct, onConflict: "school_id,entry_key", ignorarDuplicado: true);
        if (!r.Ok)
        {
            return r.PropagarFalha<bool>();
        }

        if (r.Valor.Count == 0)
        {
            return false; // chave de passagem repetida: já estava no log
        }

        if (corpo is { } bruto)
        {
            // Perder o corpo é aceitável; perder o evento não.
            await sb.InserirAsync<JsonElement>(
                "tecnofit_turnstile_event_payloads",
                new Dictionary<string, object?> { ["event_id"] = r.Valor[0].Id, ["payload"] = bruto },
                ct);
        }

        return true;
    }

    public async Task<Resultado<bool>> PassagemJaRegistradaAsync(Guid schoolId, string chave, CancellationToken ct)
    {
        var r = await sb.ContarAsync($"tecnofit_turnstile_events?school_id=eq.{V(schoolId)}&entry_key=eq.{V(chave)}&select=id", ct);
        return r.Ok ? r.Valor > 0 : r.PropagarFalha<bool>();
    }

    public Task<Resultado<List<EventoTecnofit>>> ListarEventosAsync(Guid schoolId, int limite, CancellationToken ct) =>
        sb.SelecionarAsync<EventoTecnofit>(
            $"tecnofit_turnstile_events?school_id=eq.{V(schoolId)}&order=received_at.desc&limit={limite}" +
            "&select=id,school_id,received_at,origin,event_type,external_id,student_name,student_id,status,detail,entry_key",
            ct);

    // ── tecnofit_sync_runs ────────────────────────────────────────────────────

    private const string ColunasRodada =
        "id,school_id,kind,status,started_at,finished_at,listed_count,created_count,deactivated_count," +
        "unchanged_count,ignored_count,applied,message,api_calls";

    public async Task<Resultado<Guid>> AbrirRodadaAsync(Guid schoolId, string tipo, Guid? criadoPor, CancellationToken ct)
    {
        var r = await sb.InserirAsync<RodadaTecnofit>(
            "tecnofit_sync_runs",
            new Dictionary<string, object?>
            {
                ["school_id"] = schoolId,
                ["kind"] = tipo,
                ["status"] = "running",
                ["created_by"] = criadoPor,
            },
            ct);

        return r.Ok && r.Valor.Count == 1 ? r.Valor[0].Id : Resultado<Guid>.Falha(r.Ok ? "tecnofit_sync_runs: insert sem retorno" : r.Erro);
    }

    public Task<Resultado<Nada>> FecharRodadaAsync(Guid rodadaId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct)
    {
        var corpo = new Dictionary<string, object?>(campos) { ["finished_at"] = DateTimeOffset.UtcNow };
        return sb.AtualizarAsync($"tecnofit_sync_runs?id=eq.{V(rodadaId)}", corpo, ct);
    }

    public Task<Resultado<List<RodadaTecnofit>>> ListarRodadasAsync(Guid schoolId, int limite, CancellationToken ct) =>
        sb.SelecionarAsync<RodadaTecnofit>(
            $"tecnofit_sync_runs?school_id=eq.{V(schoolId)}&order=started_at.desc&limit={limite}&select={ColunasRodada}", ct);

    public Task<Resultado<RodadaTecnofit?>> ObterRodadaAsync(Guid schoolId, Guid rodadaId, CancellationToken ct) =>
        sb.PrimeiroAsync<RodadaTecnofit>(
            $"tecnofit_sync_runs?id=eq.{V(rodadaId)}&school_id=eq.{V(schoolId)}&select={ColunasRodada},plan", ct);

    // ── tecnofit_student_map ──────────────────────────────────────────────────

    public async Task<Resultado<Dictionary<long, Guid>>> CarregarMapaAsync(Guid schoolId, CancellationToken ct)
    {
        var r = await sb.SelecionarTudoAsync<LinhaMapa>(
            $"tecnofit_student_map?school_id=eq.{V(schoolId)}&select=tecnofit_customer_id,azulia_student_id&order=id", ct);
        return r.Ok
            ? r.Valor.GroupBy(m => m.TecnofitCustomerId).ToDictionary(g => g.Key, g => g.First().AzuliaStudentId)
            : r.PropagarFalha<Dictionary<long, Guid>>();
    }

    public async Task<Resultado<Nada>> GravarVinculoAsync(
        Guid schoolId, long idCliente, Guid studentId, long? idContrato, CancellationToken ct)
    {
        var r = await sb.InserirAsync<JsonElement>(
            "tecnofit_student_map",
            new Dictionary<string, object?>
            {
                ["school_id"] = schoolId,
                ["tecnofit_customer_id"] = idCliente,
                ["azulia_student_id"] = studentId,
                ["tecnofit_customer_contract_id"] = idContrato,
                ["synced_at"] = DateTimeOffset.UtcNow,
            },
            ct,
            onConflict: "school_id,tecnofit_customer_id",
            mesclarDuplicado: true);

        return r.Ok ? Resultado.Ok() : Resultado.Falha(r.Erro);
    }

    // ── varreduras dos workers ────────────────────────────────────────────────

    private const string ComEscola = "select=*,schools!inner(name,integration_vendor,is_active)" +
        "&schools.integration_vendor=eq.tecnofit&schools.is_active=eq.true&secret_id=not.is.null";

    public Task<Resultado<List<ConfigEscolaTecnofit>>> ListarParaReconciliacaoAsync(CancellationToken ct) =>
        sb.SelecionarTudoAsync<ConfigEscolaTecnofit>(
            $"school_tecnofit_sync?{ComEscola}&reconciliation_active=eq.true&paused_at=is.null&order=school_id", ct);

    public Task<Resultado<List<ConfigEscolaTecnofit>>> ListarParaPollingAsync(CancellationToken ct) =>
        sb.SelecionarTudoAsync<ConfigEscolaTecnofit>(
            $"school_tecnofit_sync?{ComEscola}&turnstile_active=eq.true&order=school_id", ct);

    // ── alunos ────────────────────────────────────────────────────────────────

    public Task<Resultado<List<AlunoLocal>>> CarregarAlunosAsync(Guid schoolId, CancellationToken ct) =>
        azulia.CarregarAlunosAsync(schoolId, ct);

    public Task<Resultado<int>> ContarAlunosAtivosAsync(Guid schoolId, CancellationToken ct) =>
        azulia.ContarAlunosAtivosAsync(schoolId, ct);

    public Task<Resultado<TurmasDeEspera>> ObterTurmasDeEsperaAsync(Guid schoolId, CancellationToken ct) =>
        azulia.ObterTurmasDeEsperaAsync(schoolId, ct);

    public Task<Resultado<Guid>> CriarAlunoAsync(Guid schoolId, AlunoACriar novo, Guid turmaRetencao, CancellationToken ct) =>
        azulia.CriarAlunoAsync(schoolId, novo, turmaRetencao, Tecnofit, ct);

    public Task<Resultado<Nada>> DesativarAlunoAsync(Guid schoolId, Guid studentId, Guid turmaInativos, CancellationToken ct) =>
        azulia.DesativarAlunoAsync(schoolId, studentId, turmaInativos, ct);

    public Task<Resultado<AlunoDaCatraca?>> ResolverAlunoAsync(Guid schoolId, long idCliente, CancellationToken ct) =>
        azulia.ResolverAlunoAsync(schoolId, idCliente, Tecnofit, ct);

    public Task<Resultado<JsonElement>> RegistrarPresencaAsync(
        Guid schoolId, Guid studentId, DateOnly data, TimeOnly hora, object detalhe, CancellationToken ct) =>
        azulia.RegistrarPresencaAsync(schoolId, studentId, data, hora, detalhe, Tecnofit, ct);

    public Task NotificarChegadaAsync(Guid schoolId, int quantidade, CancellationToken ct) =>
        azulia.NotificarChegadaAsync(schoolId, quantidade, Tecnofit, ct);

    public Task NotificarPausaAsync(Guid schoolId, string nomeEscola, string motivo, CancellationToken ct) =>
        azulia.NotificarPausaAsync(schoolId, nomeEscola, motivo, Tecnofit, ct);

    private static string? Cortar(string? s, int max) => s is null || s.Length <= max ? s : s[..max];

    private sealed record LinhaMapa(long TecnofitCustomerId, Guid AzuliaStudentId);
}

/// <summary>Formatação de hora de parede para as colunas <c>timestamp</c> sem fuso.</summary>
internal static class Parede
{
    public static string Texto(DateTime parede) => parede.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
}
