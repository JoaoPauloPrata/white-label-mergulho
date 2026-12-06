using System.Globalization;
using AzuliaEvo.Core;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Tecnofit;

namespace AzuliaEvo.Api.Endpoints;

/// <summary>
/// O estado da integração Tecnofit de uma escola, no formato que
/// <c>/integracao-tecnofit</c> desenha. O espelho de <see cref="TelaEvo"/>.
/// </summary>
/// <remarks>
/// <b>A credencial não sai daqui</b> — só os quatro últimos caracteres da API_KEY e a
/// data. Não há cota nem plano: a Tecnofit limita por minuto, não por mês.
/// </remarks>
public static class TelaTecnofit
{
    public static async Task<Resultado<object>> MontarAsync(
        Guid schoolId, IRepositorioTecnofit repo, TimeProvider tempo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(tempo);

        var cfgT = repo.ObterConfigAsync(schoolId, ct);
        var eventosT = repo.ListarEventosAsync(schoolId, 25, ct);
        var rodadasT = repo.ListarRodadasAsync(schoolId, 8, ct);
        var ativosT = repo.ContarAlunosAtivosAsync(schoolId, ct);
        var mapaT = repo.CarregarMapaAsync(schoolId, ct);
        await Task.WhenAll(cfgT, eventosT, rodadasT, ativosT, mapaT);

        var cfgR = await cfgT;
        if (!cfgR.Ok)
        {
            return cfgR.PropagarFalha<object>();
        }

        var cfg = cfgR.Valor ?? new ConfigEscolaTecnofit { SchoolId = schoolId };
        var eventos = (await eventosT).Valor ?? [];
        var rodadas = (await rodadasT).Valor ?? [];

        var corte = tempo.GetUtcNow().AddHours(-24);
        var ultimas24h = eventos.Where(e => e.ReceivedAt >= corte).ToList();
        var emAndamento = rodadas.FirstOrDefault(r => r.Status == "running" && ServicoDeSincronizacaoTecnofit.Progresso(r.Id) is not null);

        return new Dictionary<string, object?>
        {
            ["configurada"] = cfg.TemCredencial,
            ["apiBaseUrl"] = cfg.ApiBaseUrl,
            ["chaveUltimos4"] = cfg.ApiKeyLast4,
            ["chaveDesde"] = cfg.ApiKeySetAt,
            ["unidade"] = cfg.TecnofitCompanyId is { } u
                ? new Dictionary<string, object?> { ["id"] = u, ["nome"] = cfg.TecnofitCompanyName }
                : null,
            ["conexaoOk"] = cfg.ConnectionOk,
            ["conexaoEm"] = cfg.ConnectionCheckedAt,
            ["alunosVisiveis"] = cfg.ConnectionStudentsVisible,

            ["polling"] = new Dictionary<string, object?>
            {
                ["intervaloMinutos"] = cfg.PollingIntervalMinutes,
                ["janelaInicio"] = cfg.PollingWindowStart.ToString("HH:mm", CultureInfo.InvariantCulture),
                ["janelaFim"] = cfg.PollingWindowEnd.ToString("HH:mm", CultureInfo.InvariantCulture),
                ["ultimaLeitura"] = cfg.LastPolledAt,
                ["lidoAte"] = cfg.LastAttendancesReadUntil?.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                ["leiturasPorDia"] = EstimarLeiturasPorDia(cfg),
            },

            ["catracaAtiva"] = cfg.TurnstileActive,
            ["presencaAutomaticaAtiva"] = cfg.AutoAttendanceActive,
            ["reconciliacaoAtiva"] = cfg.ReconciliationActive,
            ["pausadaEm"] = cfg.PausedAt,
            ["pausadaPorque"] = cfg.PausedReason,
            ["limiteDesativacaoPct"] = cfg.DeactivationLimitPct,

            ["modalidades"] = cfg.ModalityIds
                .Select((id, i) => new Dictionary<string, object?>
                {
                    ["id"] = id,
                    ["nome"] = i < cfg.ModalityNames.Length ? cfg.ModalityNames[i] : id.ToString(CultureInfo.InvariantCulture),
                })
                .ToList(),
            ["filtroIdadeAtivo"] = cfg.AgeFilterActive,
            ["filtroIdadeMaxima"] = cfg.AgeFilterMaxAge,
            ["ultimaConciliacao"] = cfg.LastReconciliationAt,
            ["ultimaVarreduraCompleta"] = cfg.LastFullSweepAt,

            ["eventos"] = eventos.Select(e => new Dictionary<string, object?>
            {
                ["id"] = e.Id,
                ["recebidoEm"] = e.ReceivedAt,
                ["origem"] = e.Origin,
                ["tipo"] = e.EventType,
                ["idExterno"] = e.ExternalId,
                ["aluno"] = e.StudentName,
                ["status"] = e.Status,
                ["detalhe"] = e.Detail,
            }).ToList(),
            ["eventos24h"] = new Dictionary<string, object?>
            {
                ["total"] = ultimas24h.Count,
                ["processados"] = ultimas24h.Count(e => e.Status == StatusEvento.Processado),
                ["ignorados"] = ultimas24h.Count(e => e.Status is StatusEvento.Ignorado or StatusEvento.Duplicado),
                ["erros"] = ultimas24h.Count(e => e.Status == StatusEvento.Erro),
            },

            ["rodadas"] = rodadas.Select(r => new Dictionary<string, object?>
            {
                ["id"] = r.Id,
                ["tipo"] = r.Kind,
                ["status"] = r.Status,
                ["inicio"] = r.StartedAt,
                ["fim"] = r.FinishedAt,
                ["listados"] = r.ListedCount,
                ["criados"] = r.CreatedCount,
                ["desativados"] = r.DeactivatedCount,
                ["semMudanca"] = r.UnchangedCount,
                ["ignorados"] = r.IgnoredCount,
                ["aplicada"] = r.Applied,
                ["mensagem"] = r.Message,
                ["requisicoes"] = r.ApiCalls,
            }).ToList(),
            ["rodadaEmAndamento"] = emAndamento is null
                ? null
                : new Dictionary<string, object?>
                {
                    ["id"] = emAndamento.Id,
                    ["tipo"] = emAndamento.Kind,
                    ["progresso"] = ServicoDeSincronizacaoTecnofit.Progresso(emAndamento.Id),
                },

            ["alunosNaAzulia"] = (await ativosT).Valor,
            ["alunosVinculados"] = (await mapaT).Valor?.Count ?? 0,
        };
    }

    /// <summary>Quantas leituras por dia o polling configurado faz.</summary>
    public static int EstimarLeiturasPorDia(ConfigEscolaTecnofit cfg)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        var minutos = (cfg.PollingWindowEnd - cfg.PollingWindowStart).TotalMinutes;
        return minutos <= 0 ? 0 : (int)Math.Floor(minutos / cfg.PollingIntervalMinutes) + 1;
    }
}
