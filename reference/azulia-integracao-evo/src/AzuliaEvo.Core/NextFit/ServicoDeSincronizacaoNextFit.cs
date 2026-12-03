using System.Collections.Concurrent;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Conciliacao;
using AzuliaEvo.Core.Evo;
using Microsoft.Extensions.Logging;

namespace AzuliaEvo.Core.NextFit;

/// <summary>
/// Orquestra uma rodada da Next Fit: Next Fit → plano → travas → escrita no Azulia.
/// </summary>
/// <remarks>
/// <para>
/// O mesmo desenho da Tecnofit, com o mesmo <see cref="Planejador"/> e as mesmas
/// duas travas:
/// </para>
/// <list type="bullet">
///   <item>
///     <b>Trava A</b> — qualquer listagem incompleta (rede, HTTP, limite): nada se
///     aplica, a rodada fecha <c>partial</c>.
///   </item>
///   <item>
///     <b>Trava B</b> — desativações acima de <c>deactivation_limit_pct</c> numa rodada
///     automática: nada se aplica, a escola pausa, todo admin Azulia é notificado.
///   </item>
/// </list>
/// <para>
/// <b>Toda rodada é completa.</b> A Next Fit TEM filtro de "alterados desde"
/// (<c>DataAlteracaoInicio</c>), mas a rodada completa custa poucas requisições — a
/// lista de clientes e a lista de contratos de todos, paginadas —, então a
/// incremental ficou para quando uma academia grande precisar.
/// </para>
/// <para>
/// <b>Sem responsável</b> (decisão do dono, 2026-12-02) e <b>sem catraca</b> (a API
/// Pública não tem acessos).
/// </para>
/// </remarks>
public sealed class ServicoDeSincronizacaoNextFit(
    IRepositorioNextFit repo,
    IFabricaClienteNextFit fabrica,
    TimeProvider tempo,
    ILogger<ServicoDeSincronizacaoNextFit> log)
{
    internal const string Fornecedor = "Next Fit";

    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> Travas = new();

    private static readonly ConcurrentDictionary<Guid, string> Progressos = new();

    /// <summary>O que a rodada em andamento está fazendo agora ("lista de contratos").</summary>
    public static string? Progresso(Guid rodadaId) => Progressos.TryGetValue(rodadaId, out var p) ? p : null;

    /// <summary>Roda inteira e devolve o desfecho — o caminho do worker e dos testes.</summary>
    public async Task<ResultadoRodada> ExecutarAsync(Guid schoolId, ModoRodada modo, Guid? criadoPor, CancellationToken ct)
    {
        var trava = Travas.GetOrAdd(schoolId, _ => new SemaphoreSlim(1, 1));
        if (!await trava.WaitAsync(TimeSpan.Zero, ct))
        {
            return Erro("já existe uma rodada em andamento para esta escola");
        }

        try
        {
            var aberta = await AbrirAsync(schoolId, modo, criadoPor, ct);
            return aberta.Ok ? await RodarEFecharAsync(aberta.Valor, ct) : Erro(aberta.Erro);
        }
        finally
        {
            trava.Release();
        }
    }

    /// <summary>
    /// Abre a rodada e devolve o id na hora; o resto roda em segundo plano. A tela
    /// acompanha pela rodada (<c>nextfit_sync_runs</c>) e por <see cref="Progresso"/>.
    /// </summary>
    /// <param name="ctFundo">Cancela a rodada em segundo plano — o desligamento da API.</param>
    public async Task<Resultado<Guid>> IniciarAsync(Guid schoolId, ModoRodada modo, Guid? criadoPor, CancellationToken ctFundo)
    {
        var trava = Travas.GetOrAdd(schoolId, _ => new SemaphoreSlim(1, 1));
        if (!await trava.WaitAsync(TimeSpan.Zero, CancellationToken.None))
        {
            return Resultado<Guid>.Falha("já existe uma rodada em andamento para esta escola");
        }

        Resultado<Rodada> aberta;
        try
        {
            aberta = await AbrirAsync(schoolId, modo, criadoPor, ctFundo);
        }
        catch
        {
            trava.Release();
            throw;
        }

        if (!aberta.Ok)
        {
            trava.Release();
            return aberta.PropagarFalha<Guid>();
        }

        _ = Task.Run(
            async () =>
            {
                try
                {
                    await RodarEFecharAsync(aberta.Valor, ctFundo);
                }
                finally
                {
                    trava.Release();
                }
            },
            CancellationToken.None);

        return aberta.Valor.Id;
    }

    private sealed record Rodada(Guid Id, ConfigEscolaNextFit Config, ModoRodada Modo);

    private async Task<Resultado<Rodada>> AbrirAsync(Guid schoolId, ModoRodada modo, Guid? criadoPor, CancellationToken ct)
    {
        var cfgR = await repo.ObterConfigAsync(schoolId, ct);
        if (!cfgR.Ok)
        {
            return cfgR.PropagarFalha<Rodada>();
        }

        if (cfgR.Valor is not { } cfg)
        {
            return Resultado<Rodada>.Falha("esta escola ainda não tem integração Next Fit configurada");
        }

        if (modo != ModoRodada.Previa && cfg.EstaPausada)
        {
            return Resultado<Rodada>.Falha("a integração está pausada pela trava de segurança — use \"Retomar integração\" antes");
        }

        // Toda rodada é completa (ver o cabeçalho da classe).
        if (modo == ModoRodada.Incremental)
        {
            modo = ModoRodada.Completa;
        }

        var abrir = await repo.AbrirRodadaAsync(schoolId, TipoDaRodada(modo), criadoPor, ct);
        return abrir.Ok ? new Rodada(abrir.Valor, cfg, modo) : abrir.PropagarFalha<Rodada>();
    }

    private async Task<ResultadoRodada> RodarEFecharAsync(Rodada rodada, CancellationToken ct)
    {
        IClienteNextFit? cliente = null;
        Progressos[rodada.Id] = "começando";

        try
        {
            var resultado = await RodarAsync(rodada, c => cliente = c, ct);
            resultado = resultado with { RodadaId = rodada.Id, Requisicoes = cliente?.RequisicoesFeitas ?? 0 };
            await FecharAsync(rodada.Id, resultado, CancellationToken.None);
            return resultado;
        }
        catch (Exception e)
        {
            // Cancelamento (a API desligando) também fecha a rodada: "running" para
            // sempre travaria a leitura da tela.
            if (e is not OperationCanceledException)
            {
                LogFalha(log, rodada.Config.SchoolId, e);
            }

            var falha = new ResultadoRodada
            {
                RodadaId = rodada.Id,
                Status = "error",
                Mensagem = e is OperationCanceledException ? "rodada interrompida — a API foi reiniciada" : "falha inesperada: " + e.Message,
                Requisicoes = cliente?.RequisicoesFeitas ?? 0,
            };
            await FecharAsync(rodada.Id, falha, CancellationToken.None);
            return falha;
        }
        finally
        {
            Progressos.TryRemove(rodada.Id, out _);
        }
    }

    private async Task<ResultadoRodada> RodarAsync(Rodada rodada, Action<IClienteNextFit> guardarCliente, CancellationToken ct)
    {
        var (rodadaId, cfg, modo) = rodada;

        if (cfg.ContractBaseIds.Length == 0)
        {
            return new ResultadoRodada { Status = "error", Mensagem = "nenhum plano marcado em \"O que é natação\"" };
        }

        var clienteR = await fabrica.CriarAsync(cfg, ct);
        if (!clienteR.Ok)
        {
            return new ResultadoRodada { Status = "error", Mensagem = clienteR.Erro };
        }

        var cliente = clienteR.Valor;
        guardarCliente(cliente);

        // ── Trava A: tudo ou nada ─────────────────────────────────────────────
        Progressos[rodadaId] = "lista de contratos";
        var contratos = await cliente.ListarContratosAsync(ct);
        if (!contratos.Ok)
        {
            return new ResultadoRodada { Status = "partial", Mensagem = "listagem de contratos incompleta: " + contratos.Erro };
        }

        var escopo = cfg.ContractBaseIds.ToHashSet();
        var porCliente = NextFitMapeador.ContratosPorCliente(contratos.Valor, escopo);
        if (porCliente.Count == 0)
        {
            // Nenhum contrato nos planos marcados: a varredura leria "ninguém faz
            // natação" e desativaria a escola inteira. Para aqui.
            return new ResultadoRodada
            {
                Status = "error",
                Mensagem = "nenhum contrato da Next Fit está nos planos marcados — confira \"O que é natação\"",
            };
        }

        Progressos[rodadaId] = "lista de alunos";
        var pessoas = await cliente.ListarClientesAsync(ct);
        if (!pessoas.Ok)
        {
            return new ResultadoRodada { Status = "partial", Mensagem = "listagem de alunos incompleta: " + pessoas.Erro };
        }

        var locais = await repo.CarregarAlunosAsync(cfg.SchoolId, ct);
        if (!locais.Ok)
        {
            return new ResultadoRodada { Status = "error", Mensagem = locais.Erro };
        }

        var mapa = await repo.CarregarMapaAsync(cfg.SchoolId, ct);
        if (!mapa.Ok)
        {
            return new ResultadoRodada { Status = "error", Mensagem = mapa.Erro };
        }

        var daNextFit = new List<AlunoEvo>();
        foreach (var p in pessoas.Valor.Where(p => p.Id is > 0).DistinctBy(p => p.Id))
        {
            if (porCliente.TryGetValue(p.Id!.Value, out var dele) && NextFitMapeador.ParaAluno(p, dele) is { } aluno)
            {
                daNextFit.Add(aluno);
            }
        }

        var hoje = Relogio.HojeParede(tempo);
        var plano = Planejador.Montar(
            daNextFit,
            locais.Valor,
            mapa.Valor,
            new FiltroIdade(cfg.AgeFilterActive, cfg.AgeFilterMaxAge),
            hoje,
            varreduraCompleta: true,
            Fornecedor);

        if (modo == ModoRodada.Previa)
        {
            return new ResultadoRodada { Status = "ok", Plano = plano, Mensagem = "prévia — nada foi aplicado" };
        }

        // ── Trava B: só nas rodadas automáticas ───────────────────────────────
        if (modo == ModoRodada.Completa && plano.AvaliarTravaB(cfg.DeactivationLimitPct) is { } motivo)
        {
            await repo.AtualizarConfigAsync(
                cfg.SchoolId,
                new Dictionary<string, object?>
                {
                    ["paused_at"] = tempo.GetUtcNow(),
                    ["paused_reason"] = motivo,
                    ["paused_run_id"] = rodadaId,
                },
                ct);
            await repo.NotificarPausaAsync(cfg.SchoolId, cfg.Schools?.Name ?? cfg.SchoolId.ToString(), motivo, ct);
            return new ResultadoRodada { Status = "paused", Plano = plano, Mensagem = motivo };
        }

        // ── Aplicar ───────────────────────────────────────────────────────────
        Progressos[rodadaId] = "gravando na Azulia";
        var erros = new List<string>();

        if (plano.Criar.Count > 0 || plano.Desativar.Count > 0)
        {
            var turmas = await repo.ObterTurmasDeEsperaAsync(cfg.SchoolId, ct);
            if (!turmas.Ok)
            {
                return new ResultadoRodada { Status = "error", Plano = plano, Mensagem = turmas.Erro };
            }

            foreach (var novo in plano.Criar)
            {
                var criado = await repo.CriarAlunoAsync(cfg.SchoolId, novo, turmas.Valor.Retencao, ct);
                if (!criado.Ok)
                {
                    erros.Add($"criar {novo.Aluno.Nome}: {criado.Erro}");
                    continue;
                }

                var v = await repo.GravarVinculoAsync(cfg.SchoolId, novo.Aluno.IdMember, criado.Valor, novo.Aluno.IdMemberMembership, ct);
                if (!v.Ok)
                {
                    erros.Add($"vincular {novo.Aluno.Nome}: {v.Erro}");
                }
            }

            foreach (var d in plano.Desativar)
            {
                var r = await repo.DesativarAlunoAsync(cfg.SchoolId, d.StudentId, turmas.Valor.Inativos, ct);
                if (!r.Ok)
                {
                    erros.Add($"desativar {d.Nome}: {r.Erro}");
                }
            }
        }

        foreach (var v in plano.Vinculos)
        {
            var r = await repo.GravarVinculoAsync(cfg.SchoolId, v.IdMember, v.StudentId, v.IdMemberMembership, ct);
            if (!r.Ok)
            {
                erros.Add($"vínculo do aluno {v.StudentId}: {r.Erro}");
            }
        }

        await repo.AtualizarConfigAsync(
            cfg.SchoolId,
            new Dictionary<string, object?>
            {
                ["last_reconciliation_at"] = tempo.GetUtcNow(),
                ["last_full_sweep_at"] = tempo.GetUtcNow(),
            },
            ct);

        var criados = plano.Criar.Count - erros.Count(e => e.StartsWith("criar ", StringComparison.Ordinal));
        if (criados > 0)
        {
            await repo.NotificarChegadaAsync(cfg.SchoolId, criados, ct);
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

        await repo.FecharRodadaAsync(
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
                ["plan"] = p is null ? null : ResumoDoPlano.De(p, Fornecedor),
                ["message"] = mensagem,
                ["api_calls"] = r.Requisicoes,
            },
            ct);
    }

    private static string TipoDaRodada(ModoRodada modo) => modo switch
    {
        ModoRodada.Previa => TiposRodada.Previa,
        ModoRodada.CargaInicial => TiposRodada.CargaInicial,
        _ => TiposRodada.VarreduraCompleta,
    };

    private static ResultadoRodada Erro(string mensagem) => new() { Status = "error", Mensagem = mensagem };

    private static readonly Action<ILogger, Guid, Exception?> LogFalha =
        LoggerMessage.Define<Guid>(LogLevel.Error, new EventId(1, "RodadaNextFitFalhou"), "Rodada Next Fit da escola {Escola} falhou");
}
