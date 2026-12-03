using System.Text.Json;
using AzuliaEvo.Core.Conciliacao;

namespace AzuliaEvo.Core.Azulia;

/// <summary>As tabelas <c>evo_*</c> e <c>school_evo_sync</c>.</summary>
public interface IRepositorioEvo
{
    Task<Resultado<ConfigEscolaEvo?>> ObterConfigAsync(Guid schoolId, CancellationToken ct);

    /// <summary>UPDATE parcial em <c>school_evo_sync</c>. Cria a linha antes, se não existir.</summary>
    Task<Resultado<Nada>> AtualizarConfigAsync(Guid schoolId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct);

    Task<Resultado<Nada>> GravarCredencialAsync(Guid schoolId, string dns, long? branchId, string? branchName, string secret, CancellationToken ct);

    Task<Resultado<string>> ObterSecretAsync(Guid schoolId, CancellationToken ct);

    /// <summary><c>evo_reservar_requisicoes</c>. Recusa vira falha com o motivo.</summary>
    Task<Resultado<Nada>> ReservarRequisicoesAsync(Guid schoolId, int quantidade, int? limiteDia, int? limiteMes, CancellationToken ct);

    Task<Resultado<List<TokenWebhook>>> ListarTokensVivosAsync(Guid schoolId, CancellationToken ct);

    Task<Resultado<TokenWebhook>> InserirTokenAsync(Guid schoolId, string sha256, string prefixo, Guid? criadoPor, CancellationToken ct);

    /// <param name="filtro">
    /// Recorte extra do PostgREST sobre os tokens não revogados — ex.: <c>grace_until=is.null</c>
    /// (só o vigente) ou <c>grace_until=not.is.null</c> (só os que já estão em graça).
    /// </param>
    Task<Resultado<Nada>> AtualizarTokensVivosAsync(Guid schoolId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct, string? filtro = null);

    Task<Resultado<Nada>> AtualizarTokenAsync(Guid tokenId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct);

    Task<Resultado<TokenWebhook?>> ResolverTokenAsync(string sha256, CancellationToken ct);

    /// <summary>Grava o evento (e o corpo bruto, se houver). Chave de passagem repetida: devolve <c>false</c>.</summary>
    Task<Resultado<bool>> RegistrarEventoAsync(EventoEvo evento, JsonElement? corpo, CancellationToken ct);

    Task<Resultado<bool>> PassagemJaRegistradaAsync(Guid schoolId, string chave, CancellationToken ct);

    Task<Resultado<List<EventoEvo>>> ListarEventosAsync(Guid schoolId, int limite, CancellationToken ct);

    Task<Resultado<Guid>> AbrirRodadaAsync(Guid schoolId, string tipo, Guid? criadoPor, CancellationToken ct);

    Task<Resultado<Nada>> FecharRodadaAsync(Guid rodadaId, IReadOnlyDictionary<string, object?> campos, CancellationToken ct);

    Task<Resultado<List<RodadaEvo>>> ListarRodadasAsync(Guid schoolId, int limite, CancellationToken ct);

    /// <summary>idMember → students.id.</summary>
    Task<Resultado<Dictionary<long, Guid>>> CarregarMapaAsync(Guid schoolId, CancellationToken ct);

    Task<Resultado<Nada>> GravarVinculoAsync(Guid schoolId, long idMember, Guid studentId, long? idMemberMembership, CancellationToken ct);

    /// <summary>Escolas com conciliação ligada, credencial, sem pausa, vendor EVO e ativas.</summary>
    Task<Resultado<List<ConfigEscolaEvo>>> ListarParaReconciliacaoAsync(CancellationToken ct);

    /// <summary>Escolas com catraca ligada em modo polling, credencial, vendor EVO e ativas.</summary>
    Task<Resultado<List<ConfigEscolaEvo>>> ListarParaPollingAsync(CancellationToken ct);
}

/// <summary>As tabelas do produto Azulia que a integração lê e escreve.</summary>
public interface IRepositorioAlunos
{
    Task<Resultado<EscolaAzulia?>> ObterEscolaAsync(Guid schoolId, CancellationToken ct);

    Task<Resultado<bool>> EhAdminAzuliaAsync(Guid userId, CancellationToken ct);

    /// <summary>Alunos da escola que têm <c>external_id</c>, com o público (adulto/criança) resolvido.</summary>
    Task<Resultado<List<AlunoLocal>>> CarregarAlunosAsync(Guid schoolId, CancellationToken ct);

    Task<Resultado<int>> ContarAlunosAtivosAsync(Guid schoolId, CancellationToken ct);

    /// <summary>
    /// Exatamente UMA turma de espera infantil e UMA turma "Inativos" infantil.
    /// Zero ou duas falham a rodada: pousar aluno na turma errada é pior que não pousar.
    /// </summary>
    Task<Resultado<TurmasDeEspera>> ObterTurmasDeEsperaAsync(Guid schoolId, CancellationToken ct);

    /// <summary><c>create_student_with_enrollment</c> — aluno e matrícula na turma de espera, numa transação.</summary>
    Task<Resultado<Guid>> CriarAlunoAsync(Guid schoolId, AlunoACriar novo, Guid turmaRetencao, CancellationToken ct);

    Task<Resultado<Nada>> DesativarAlunoAsync(Guid schoolId, Guid studentId, Guid turmaInativos, CancellationToken ct);

    /// <summary>Pelo mapa e depois por <c>external_id</c>. Nunca cria.</summary>
    Task<Resultado<AlunoDaCatraca?>> ResolverAlunoAsync(Guid schoolId, long idMember, CancellationToken ct);

    /// <summary><c>register_turnstile_attendance</c> com <c>p_source = 'evo_turnstile'</c>. Devolve o JSON da RPC.</summary>
    Task<Resultado<JsonElement>> RegistrarPresencaAsync(Guid schoolId, Guid studentId, DateOnly data, TimeOnly hora, object detalhe, CancellationToken ct);

    Task NotificarChegadaAsync(Guid schoolId, int quantidade, CancellationToken ct);

    Task NotificarPausaAsync(Guid schoolId, string nomeEscola, string motivo, CancellationToken ct);
}
