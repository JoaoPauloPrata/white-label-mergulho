using System.Text.Json;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Conciliacao;
using static AzuliaEvo.Core.Azulia.ClienteSupabase;

namespace AzuliaEvo.Core.NextFit;

/// <summary>
/// Tudo o que a integração Next Fit lê e escreve no Azulia: as tabelas
/// <c>nextfit_*</c> e <c>school_nextfit_sync</c>, e as operações de aluno que ela
/// divide com a EVO e a Tecnofit. Sem catraca: a API Pública da Next Fit não tem
/// acessos.
/// </summary>
public interface IRepositorioNextFit
{
    // ── configuração e cofre ─────────────────────────────────────────────────

    Task<Resultado<ConfigEscolaNextFit?>> ObterConfigAsync(Guid schoolId, CancellationToken ct);

    /// <summary>UPDATE parcial em <c>school_nextfit_sync</c>. Cria a linha antes, se não existir.</summary>
    Task<Resultado<Nada>> AtualizarConfigAsync(Guid schoolId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct);

    Task<Resultado<Nada>> GravarCredencialAsync(Guid schoolId, string apiKey, string apiBaseUrl, CancellationToken ct);

    Task<Resultado<string>> ObterCredencialAsync(Guid schoolId, CancellationToken ct);

    // ── rodadas ──────────────────────────────────────────────────────────────

    Task<Resultado<Guid>> AbrirRodadaAsync(Guid schoolId, string tipo, Guid? criadoPor, CancellationToken ct);

    Task<Resultado<Nada>> FecharRodadaAsync(Guid rodadaId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct);

    Task<Resultado<List<RodadaNextFit>>> ListarRodadasAsync(Guid schoolId, int limite, CancellationToken ct);

    /// <summary>Uma rodada, com o plano — sempre da escola informada.</summary>
    Task<Resultado<RodadaNextFit?>> ObterRodadaAsync(Guid schoolId, Guid rodadaId, CancellationToken ct);

    // ── identidade ───────────────────────────────────────────────────────────

    /// <summary>id do cliente na Next Fit → students.id.</summary>
    Task<Resultado<Dictionary<long, Guid>>> CarregarMapaAsync(Guid schoolId, CancellationToken ct);

    Task<Resultado<Nada>> GravarVinculoAsync(Guid schoolId, long idCliente, Guid studentId, long? idContrato, CancellationToken ct);

    // ── varredura do worker ──────────────────────────────────────────────────

    /// <summary>Escolas com conciliação ligada, credencial, sem pausa, vendor Next Fit e ativas.</summary>
    Task<Resultado<List<ConfigEscolaNextFit>>> ListarParaReconciliacaoAsync(CancellationToken ct);

    // ── alunos (as mesmas operações da EVO, com o nome da Next Fit) ──────────

    Task<Resultado<List<AlunoLocal>>> CarregarAlunosAsync(Guid schoolId, CancellationToken ct);

    Task<Resultado<int>> ContarAlunosAtivosAsync(Guid schoolId, CancellationToken ct);

    Task<Resultado<TurmasDeEspera>> ObterTurmasDeEsperaAsync(Guid schoolId, CancellationToken ct);

    Task<Resultado<Guid>> CriarAlunoAsync(Guid schoolId, AlunoACriar novo, Guid turmaRetencao, CancellationToken ct);

    Task<Resultado<Nada>> DesativarAlunoAsync(Guid schoolId, Guid studentId, Guid turmaInativos, CancellationToken ct);

    Task NotificarChegadaAsync(Guid schoolId, int quantidade, CancellationToken ct);

    Task NotificarPausaAsync(Guid schoolId, string nomeEscola, string motivo, CancellationToken ct);
}

/// <summary>
/// Leitura e escrita no Supabase do Azulia, com <c>service_role</c>.
/// </summary>
/// <remarks>
/// <b>Toda consulta filtra por <c>school_id</c>.</b> A service role ignora o RLS, então
/// a fronteira entre escolas é feita aqui, à mão — como nos repositórios da EVO e da
/// Tecnofit.
/// </remarks>
public sealed class RepositorioNextFit(ClienteSupabase sb, RepositorioAzulia azulia) : IRepositorioNextFit
{
    internal static readonly Fornecedor NextFit = new(
        Nome: "Next Fit",
        // Sem catraca: nenhuma presença é gravada com esta origem (e o CHECK de
        // attendances.source nem a aceita). Fica aqui porque o Fornecedor exige.
        OrigemPresenca: "nextfit_turnstile",
        OrigemNotificacao: "nextfit_reconciliacao",
        ResponsavelPadrao: "Responsável não informado (Next Fit)",
        TelefonePadrao: "Não informado (Next Fit)",
        EmailPadrao: "nao-informado@nextfit.importado",
        TabelaMapa: "nextfit_student_map",
        ColunaIdMapa: "nextfit_client_id");

    // ── school_nextfit_sync ───────────────────────────────────────────────────

    public Task<Resultado<ConfigEscolaNextFit?>> ObterConfigAsync(Guid schoolId, CancellationToken ct) =>
        sb.PrimeiroAsync<ConfigEscolaNextFit>($"school_nextfit_sync?school_id=eq.{V(schoolId)}&select=*", ct);

    public async Task<Resultado<Nada>> AtualizarConfigAsync(
        Guid schoolId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct)
    {
        var corpo = new Dictionary<string, object?>(campos)
        {
            ["school_id"] = schoolId,
            ["updated_at"] = DateTimeOffset.UtcNow,
        };

        var r = await sb.InserirAsync<JsonElement>("school_nextfit_sync", corpo, ct, onConflict: "school_id", mesclarDuplicado: true);
        return r.Ok ? Resultado.Ok() : Resultado.Falha(r.Erro);
    }

    public async Task<Resultado<Nada>> GravarCredencialAsync(Guid schoolId, string apiKey, string apiBaseUrl, CancellationToken ct)
    {
        var r = await sb.RpcAsync(
            "nextfit_set_credential",
            new Dictionary<string, object?>
            {
                ["p_school_id"] = schoolId,
                ["p_api_key"] = apiKey,
                ["p_api_base_url"] = apiBaseUrl,
            },
            ct);

        return r.Ok ? Resultado.Ok() : Resultado.Falha("cofre: " + r.Erro);
    }

    public async Task<Resultado<string>> ObterCredencialAsync(Guid schoolId, CancellationToken ct)
    {
        var r = await sb.RpcAsync("nextfit_get_credential", new Dictionary<string, object?> { ["p_school_id"] = schoolId }, ct);
        if (!r.Ok)
        {
            return Resultado<string>.Falha("cofre: " + r.Erro);
        }

        return r.Valor.ValueKind == JsonValueKind.String && r.Valor.GetString() is { Length: > 0 } chave
            ? chave
            : Resultado<string>.Falha("Api Key da Next Fit não encontrada no cofre — cadastre a credencial");
    }

    // ── nextfit_sync_runs ─────────────────────────────────────────────────────

    private const string ColunasRodada =
        "id,school_id,kind,status,started_at,finished_at,listed_count,created_count,deactivated_count," +
        "unchanged_count,ignored_count,applied,message,api_calls";

    public async Task<Resultado<Guid>> AbrirRodadaAsync(Guid schoolId, string tipo, Guid? criadoPor, CancellationToken ct)
    {
        var r = await sb.InserirAsync<RodadaNextFit>(
            "nextfit_sync_runs",
            new Dictionary<string, object?>
            {
                ["school_id"] = schoolId,
                ["kind"] = tipo,
                ["status"] = "running",
                ["created_by"] = criadoPor,
            },
            ct);

        return r.Ok && r.Valor.Count == 1 ? r.Valor[0].Id : Resultado<Guid>.Falha(r.Ok ? "nextfit_sync_runs: insert sem retorno" : r.Erro);
    }

    public Task<Resultado<Nada>> FecharRodadaAsync(Guid rodadaId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct)
    {
        var corpo = new Dictionary<string, object?>(campos) { ["finished_at"] = DateTimeOffset.UtcNow };
        return sb.AtualizarAsync($"nextfit_sync_runs?id=eq.{V(rodadaId)}", corpo, ct);
    }

    public Task<Resultado<List<RodadaNextFit>>> ListarRodadasAsync(Guid schoolId, int limite, CancellationToken ct) =>
        sb.SelecionarAsync<RodadaNextFit>(
            $"nextfit_sync_runs?school_id=eq.{V(schoolId)}&order=started_at.desc&limit={limite}&select={ColunasRodada}", ct);

    public Task<Resultado<RodadaNextFit?>> ObterRodadaAsync(Guid schoolId, Guid rodadaId, CancellationToken ct) =>
        sb.PrimeiroAsync<RodadaNextFit>(
            $"nextfit_sync_runs?id=eq.{V(rodadaId)}&school_id=eq.{V(schoolId)}&select={ColunasRodada},plan", ct);

    // ── nextfit_student_map ───────────────────────────────────────────────────

    public async Task<Resultado<Dictionary<long, Guid>>> CarregarMapaAsync(Guid schoolId, CancellationToken ct)
    {
        var r = await sb.SelecionarTudoAsync<LinhaMapa>(
            $"nextfit_student_map?school_id=eq.{V(schoolId)}&select=nextfit_client_id,azulia_student_id&order=id", ct);
        return r.Ok
            ? r.Valor.GroupBy(m => m.NextfitClientId).ToDictionary(g => g.Key, g => g.First().AzuliaStudentId)
            : r.PropagarFalha<Dictionary<long, Guid>>();
    }

    public async Task<Resultado<Nada>> GravarVinculoAsync(
        Guid schoolId, long idCliente, Guid studentId, long? idContrato, CancellationToken ct)
    {
        var r = await sb.InserirAsync<JsonElement>(
            "nextfit_student_map",
            new Dictionary<string, object?>
            {
                ["school_id"] = schoolId,
                ["nextfit_client_id"] = idCliente,
                ["azulia_student_id"] = studentId,
                ["nextfit_client_contract_id"] = idContrato,
                ["synced_at"] = DateTimeOffset.UtcNow,
            },
            ct,
            onConflict: "school_id,nextfit_client_id",
            mesclarDuplicado: true);

        return r.Ok ? Resultado.Ok() : Resultado.Falha(r.Erro);
    }

    // ── varredura do worker ───────────────────────────────────────────────────

    public Task<Resultado<List<ConfigEscolaNextFit>>> ListarParaReconciliacaoAsync(CancellationToken ct) =>
        sb.SelecionarTudoAsync<ConfigEscolaNextFit>(
            "school_nextfit_sync?select=*,schools!inner(name,integration_vendor,is_active)" +
            "&schools.integration_vendor=eq.nextfit&schools.is_active=eq.true&secret_id=not.is.null" +
            "&reconciliation_active=eq.true&paused_at=is.null&order=school_id",
            ct);

    // ── alunos ────────────────────────────────────────────────────────────────

    public Task<Resultado<List<AlunoLocal>>> CarregarAlunosAsync(Guid schoolId, CancellationToken ct) =>
        azulia.CarregarAlunosAsync(schoolId, ct);

    public Task<Resultado<int>> ContarAlunosAtivosAsync(Guid schoolId, CancellationToken ct) =>
        azulia.ContarAlunosAtivosAsync(schoolId, ct);

    public Task<Resultado<TurmasDeEspera>> ObterTurmasDeEsperaAsync(Guid schoolId, CancellationToken ct) =>
        azulia.ObterTurmasDeEsperaAsync(schoolId, ct);

    public Task<Resultado<Guid>> CriarAlunoAsync(Guid schoolId, AlunoACriar novo, Guid turmaRetencao, CancellationToken ct) =>
        azulia.CriarAlunoAsync(schoolId, novo, turmaRetencao, NextFit, ct);

    public Task<Resultado<Nada>> DesativarAlunoAsync(Guid schoolId, Guid studentId, Guid turmaInativos, CancellationToken ct) =>
        azulia.DesativarAlunoAsync(schoolId, studentId, turmaInativos, ct);

    public Task NotificarChegadaAsync(Guid schoolId, int quantidade, CancellationToken ct) =>
        azulia.NotificarChegadaAsync(schoolId, quantidade, NextFit, ct);

    public Task NotificarPausaAsync(Guid schoolId, string nomeEscola, string motivo, CancellationToken ct) =>
        azulia.NotificarPausaAsync(schoolId, nomeEscola, motivo, NextFit, ct);

    private sealed record LinhaMapa(long NextfitClientId, Guid AzuliaStudentId);
}
