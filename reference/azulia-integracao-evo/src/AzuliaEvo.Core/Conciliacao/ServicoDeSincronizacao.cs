using System.Collections.Concurrent;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Evo;
using Microsoft.Extensions.Logging;

namespace AzuliaEvo.Core.Conciliacao;

public enum ModoRodada
{
    /// <summary>Carga inicial simulada: monta o plano, não escreve aluno nenhum.</summary>
    Previa,

    /// <summary>Carga inicial aplicada, por clique do admin depois da prévia.</summary>
    CargaInicial,

    /// <summary>Rodada diária: só quem mudou na EVO. Nunca desativa por ausência.</summary>
    Incremental,

    /// <summary>Rodada semanal: a base inteira. A única que desativa por ausência.</summary>
    Completa,
}

/// <summary>O desfecho de uma rodada, como a tela e o worker precisam.</summary>
public sealed record ResultadoRodada
{
    public Guid? RodadaId { get; init; }

    /// <summary><c>ok</c>, <c>partial</c>, <c>paused</c> ou <c>error</c> — os mesmos de <c>evo_sync_runs.status</c>.</summary>
    public required string Status { get; init; }

    public bool Aplicada { get; init; }

    public PlanoSincronizacao? Plano { get; init; }

    public string? Mensagem { get; init; }

    public IReadOnlyList<string> Erros { get; init; } = [];

    public int Requisicoes { get; init; }
}

/// <summary>
/// Orquestra uma rodada: EVO → plano → travas → escrita no Azulia.
/// </summary>
/// <remarks>
/// <para>Espelha <c>processarEscola</c> da reconciliação da Pacto, com as duas travas:</para>
/// <list type="bullet">
///   <item>
///     <b>Trava A</b> — qualquer listagem da EVO incompleta (rede, HTTP, cota): nada
///     se aplica, a rodada fecha <c>partial</c>. Não houve risco, só tentativa adiada.
///   </item>
///   <item>
///     <b>Trava B</b> — desativações acima de <c>deactivation_limit_pct</c>: nada se
///     aplica, a escola fica pausada, todo admin Azulia é notificado. Só
///     "Retomar integração" libera a próxima rodada; não existe "aplicar mesmo assim".
///   </item>
/// </list>
/// <para>
/// Uma rodada por escola de cada vez (trava em memória): o clique do admin e o
/// worker da madrugada não podem aplicar o mesmo plano duas vezes. A API roda em
/// UMA instância; com mais de uma, a trava precisa ir para o banco.
/// </para>
/// </remarks>
public sealed class ServicoDeSincronizacao(
    IRepositorioEvo evo,
    IRepositorioAlunos alunos,
    IFabricaClienteEvo fabrica,
    TimeProvider tempo,
    ILogger<ServicoDeSincronizacao> log)
{
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> Travas = new();

    public async Task<ResultadoRodada> ExecutarAsync(Guid schoolId, ModoRodada modo, Guid? criadoPor, CancellationToken ct)
    {
        var trava = Travas.GetOrAdd(schoolId, _ => new SemaphoreSlim(1, 1));
        if (!await trava.WaitAsync(TimeSpan.Zero, ct))
        {
            return new ResultadoRodada { Status = "error", Mensagem = "já existe uma rodada em andamento para esta escola" };
        }

        try
        {
            return await ExecutarSemTravaAsync(schoolId, modo, criadoPor, ct);
        }
        finally
        {
            trava.Release();
        }
    }

    private async Task<ResultadoRodada> ExecutarSemTravaAsync(Guid schoolId, ModoRodada modo, Guid? criadoPor, CancellationToken ct)
    {
        var cfgR = await evo.ObterConfigAsync(schoolId, ct);
        if (!cfgR.Ok)
        {
            return Erro(cfgR.Erro);
        }

        if (cfgR.Valor is not { } cfg)
        {
            return Erro("esta escola ainda não tem integração EVO configurada");
        }

        if (modo != ModoRodada.Previa && cfg.EstaPausada)
        {
            return Erro("a integração está pausada pela trava de segurança — use \"Retomar integração\" antes");
        }

        // Rodada incremental sem referência anterior vira completa: não há "desde quando".
        if (modo == ModoRodada.Incremental && cfg.LastReconciliationAt is null)
        {
            modo = ModoRodada.Completa;
        }

        var abrir = await evo.AbrirRodadaAsync(schoolId, TipoDaRodada(modo), criadoPor, ct);
        if (!abrir.Ok)
        {
            return Erro(abrir.Erro);
        }

        var rodadaId = abrir.Valor;
        IClienteEvo? cliente = null;

        try
        {
            var resultado = await RodarAsync(cfg, modo, rodadaId, c => cliente = c, ct);
            await FecharAsync(rodadaId, resultado with { Requisicoes = cliente?.RequisicoesFeitas ?? 0 }, ct);
            return resultado with { RodadaId = rodadaId, Requisicoes = cliente?.RequisicoesFeitas ?? 0 };
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFalha(log, schoolId, e);
            var falha = new ResultadoRodada { Status = "error", Mensagem = "falha inesperada: " + e.Message };
            await FecharAsync(rodadaId, falha, CancellationToken.None);
            return falha with { RodadaId = rodadaId };
        }
    }

    private async Task<ResultadoRodada> RodarAsync(
        ConfigEscolaEvo cfg, ModoRodada modo, Guid rodadaId, Action<IClienteEvo> guardarCliente, CancellationToken ct)
    {
        var grupos = cfg.ActivityGroupIds;
        if (grupos.Length == 0)
        {
            return new ResultadoRodada { Status = "error", Mensagem = "nenhum grupo de atividade marcado em \"O que é natação\"" };
        }

        var clienteR = await fabrica.CriarAsync(cfg, PrioridadeCota.Essencial, ct);
        if (!clienteR.Ok)
        {
            return new ResultadoRodada { Status = "error", Mensagem = clienteR.Erro };
        }

        var cliente = clienteR.Valor;
        guardarCliente(cliente);

        // ── Trava A: tudo ou nada ─────────────────────────────────────────────
        var planos = await cliente.ListarPlanosAsync(ct);
        if (!planos.Ok)
        {
            return new ResultadoRodada { Status = "partial", Mensagem = "catálogo de planos incompleto: " + planos.Erro };
        }

        var escopo = EvoMapeador.PlanosDosGrupos(planos.Valor, grupos);
        if (escopo.Count == 0)
        {
            // Sem plano no escopo, a varredura leria "ninguém faz natação" — e uma
            // completa desativaria a escola inteira. Para aqui.
            return new ResultadoRodada
            {
                Status = "error",
                Mensagem = "nenhum plano da EVO libera os grupos de atividade marcados — confira \"O que é natação\"",
            };
        }

        var hoje = Relogio.HojeParede(tempo);
        var desde = modo == ModoRodada.Incremental
            ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(cfg.LastReconciliationAt!.Value, Relogio.Fuso).DateTime).AddDays(-1)
            : (DateOnly?)null;

        var membros = await cliente.ListarMembrosAsync(desde, ct);
        if (!membros.Ok)
        {
            return new ResultadoRodada { Status = "partial", Mensagem = "listagem de alunos incompleta: " + membros.Erro };
        }

        var daEvo = membros.Valor
            .Select(m => EvoMapeador.ParaAluno(m, escopo))
            .OfType<AlunoEvo>()
            .ToList();

        var locais = await alunos.CarregarAlunosAsync(cfg.SchoolId, ct);
        if (!locais.Ok)
        {
            return new ResultadoRodada { Status = "error", Mensagem = locais.Erro };
        }

        var mapa = await evo.CarregarMapaAsync(cfg.SchoolId, ct);
        if (!mapa.Ok)
        {
            return new ResultadoRodada { Status = "error", Mensagem = mapa.Erro };
        }

        var plano = Planejador.Montar(
            daEvo,
            locais.Valor,
            mapa.Valor,
            new FiltroIdade(cfg.AgeFilterActive, cfg.AgeFilterMaxAge),
            hoje,
            varreduraCompleta: modo != ModoRodada.Incremental);

        if (modo == ModoRodada.Previa)
        {
            return new ResultadoRodada { Status = "ok", Plano = plano, Mensagem = "prévia — nada foi aplicado" };
        }

        // ── Trava B: só nas rodadas automáticas ───────────────────────────────
        // A carga inicial é aplicada pelo admin depois de ver a prévia com os
        // números; nas automáticas ninguém está olhando, e é aí que ela protege.
        if (modo is ModoRodada.Incremental or ModoRodada.Completa &&
            plano.AvaliarTravaB(cfg.DeactivationLimitPct) is { } motivo)
        {
            await evo.AtualizarConfigAsync(
                cfg.SchoolId,
                new Dictionary<string, object?>
                {
                    ["paused_at"] = tempo.GetUtcNow(),
                    ["paused_reason"] = motivo,
                    ["paused_run_id"] = rodadaId,
                },
                ct);
            await alunos.NotificarPausaAsync(cfg.SchoolId, cfg.Schools?.Name ?? cfg.SchoolId.ToString(), motivo, ct);
            return new ResultadoRodada { Status = "paused", Plano = plano, Mensagem = motivo };
        }

        // ── Aplicar ───────────────────────────────────────────────────────────
        var erros = new List<string>();

        if (plano.Criar.Count > 0 || plano.Desativar.Count > 0)
        {
            var turmas = await alunos.ObterTurmasDeEsperaAsync(cfg.SchoolId, ct);
            if (!turmas.Ok)
            {
                return new ResultadoRodada { Status = "error", Plano = plano, Mensagem = turmas.Erro };
            }

            foreach (var novo in plano.Criar)
            {
                var criado = await alunos.CriarAlunoAsync(cfg.SchoolId, novo, turmas.Valor.Retencao, ct);
                if (!criado.Ok)
                {
                    erros.Add($"criar {novo.Aluno.Nome}: {criado.Erro}");
                    continue;
                }

                // Sem este vínculo, a rodada seguinte não reconheceria quem acabou de
                // ser criado. Se falhar, o `external_id` ainda casa e a auto-cura grava.
                var v = await evo.GravarVinculoAsync(cfg.SchoolId, novo.Aluno.IdMember, criado.Valor, novo.Aluno.IdMemberMembership, ct);
                if (!v.Ok)
                {
                    erros.Add($"vincular {novo.Aluno.Nome}: {v.Erro}");
                }
            }

            foreach (var d in plano.Desativar)
            {
                var r = await alunos.DesativarAlunoAsync(cfg.SchoolId, d.StudentId, turmas.Valor.Inativos, ct);
                if (!r.Ok)
                {
                    erros.Add($"desativar {d.Nome}: {r.Erro}");
                }
            }
        }

        foreach (var v in plano.Vinculos)
        {
            var r = await evo.GravarVinculoAsync(cfg.SchoolId, v.IdMember, v.StudentId, v.IdMemberMembership, ct);
            if (!r.Ok)
            {
                erros.Add($"vínculo do aluno {v.StudentId}: {r.Erro}");
            }
        }

        var marcas = new Dictionary<string, object?> { ["last_reconciliation_at"] = tempo.GetUtcNow() };
        if (modo is ModoRodada.Completa or ModoRodada.CargaInicial)
        {
            marcas["last_full_sweep_at"] = tempo.GetUtcNow();
        }

        await evo.AtualizarConfigAsync(cfg.SchoolId, marcas, ct);

        var criados = plano.Criar.Count - erros.Count(e => e.StartsWith("criar ", StringComparison.Ordinal));
        if (criados > 0)
        {
            await alunos.NotificarChegadaAsync(cfg.SchoolId, criados, ct);
        }

        return new ResultadoRodada
        {
            Status = erros.Count > 0 ? "partial" : "ok",
            Aplicada = true,
            Plano = plano,
            Erros = erros,
            Mensagem = erros.Count > 0 ? string.Join("; ", erros) : null,
        };
    }

    private async Task FecharAsync(Guid rodadaId, ResultadoRodada r, CancellationToken ct)
    {
        var p = r.Plano;
        var mensagem = r.Mensagem is { Length: > 2000 } m ? m[..2000] : r.Mensagem;

        await evo.FecharRodadaAsync(
            rodadaId,
            new Dictionary<string, object?>
            {
                ["status"] = r.Status,
                ["applied"] = r.Aplicada,
                ["listed_count"] = p?.Listados ?? 0,
                ["created_count"] = p?.Criar.Count ?? 0,
                ["deactivated_count"] = p?.Desativar.Count ?? 0,
                ["unchanged_count"] = p?.SemMudanca ?? 0,
                ["ignored_count"] = p?.TotalIgnorados ?? 0,
                ["plan"] = p is null ? null : ResumoDoPlano.De(p),
                ["message"] = mensagem,
                ["api_calls"] = r.Requisicoes,
            },
            ct);
    }

    private static string TipoDaRodada(ModoRodada modo) => modo switch
    {
        ModoRodada.Previa => TiposRodada.Previa,
        ModoRodada.CargaInicial => TiposRodada.CargaInicial,
        ModoRodada.Incremental => TiposRodada.Reconciliacao,
        _ => TiposRodada.VarreduraCompleta,
    };

    private static ResultadoRodada Erro(string mensagem) => new() { Status = "error", Mensagem = mensagem };

    private static readonly Action<ILogger, Guid, Exception?> LogFalha =
        LoggerMessage.Define<Guid>(LogLevel.Error, new EventId(1, "RodadaFalhou"), "Rodada EVO da escola {Escola} falhou");
}

/// <summary>
/// O plano no formato <c>ReconcilePlan</c> da Pacto (<c>students-bulk.functions.ts</c>),
/// para a tela reaproveitar <c>PactoReconcilePreview</c>. <c>matricula</c> aqui é o
/// <c>idMember</c>. É também o que fica em <c>evo_sync_runs.plan</c>.
/// </summary>
public static class ResumoDoPlano
{
    public static object De(PlanoSincronizacao p, string fornecedor = "EVO")
    {
        ArgumentNullException.ThrowIfNull(p);
        var ci = System.Globalization.CultureInfo.InvariantCulture;

        return new Dictionary<string, object?>
        {
            ["toCreate"] = p.Criar.Select(c => new Dictionary<string, object?>
            {
                ["matricula"] = c.Aluno.IdMember,
                ["full_name"] = c.Aluno.Nome,
                ["birth_date"] = c.Aluno.Nascimento?.ToString("yyyy-MM-dd", ci),
                ["enrollment_date"] = c.DataMatricula.ToString("yyyy-MM-dd", ci),
            }).ToList(),
            ["toDeactivate"] = p.Desativar.Select(d => new Dictionary<string, object?>
            {
                ["student_id"] = d.StudentId,
                ["external_id"] = d.ExternalId,
                ["full_name"] = d.Nome,
                ["motivo"] = d.Motivo,
                ["situacao_raw"] = d.Motivo == MotivosDesativacao.Status ? $"contrato de natação encerrado na {fornecedor}" : null,
            }).ToList(),
            ["noChange"] = p.SemMudancaLista.Select(n => new Dictionary<string, object?>
            {
                ["matricula"] = n.IdMember,
                ["full_name"] = n.Nome,
            }).ToList(),
            ["toIgnore"] = p.IgnoradosLista.Select(i => new Dictionary<string, object?>
            {
                ["matricula"] = i.IdMember,
                ["nome"] = i.Nome,
                ["motivo"] = i.Motivo,
                ["detalhe"] = i.Detalhe,
            }).ToList(),
            ["linksToFix"] = p.Vinculos.Count,
            ["listed"] = p.Listados,
        };
    }
}
