using System.Globalization;
using AzuliaEvo.Core;
using AzuliaEvo.Core.Azulia;

namespace AzuliaEvo.Api.Endpoints;

/// <summary>
/// O estado da integração de uma escola, no formato que <c>/integracao-evo</c> desenha.
/// </summary>
/// <remarks>
/// <b>A credencial não sai daqui</b> — só os quatro últimos caracteres e a data.
/// Equivale ao <c>montarConfig</c> de <c>pacto-credencial.functions.ts</c>.
/// </remarks>
public static class TelaEvo
{
    public static async Task<Resultado<object>> MontarAsync(
        Guid schoolId,
        IRepositorioEvo evo,
        IRepositorioAlunos alunos,
        TimeProvider tempo,
        CancellationToken ct)
    {
        var cfgT = evo.ObterConfigAsync(schoolId, ct);
        var tokensT = evo.ListarTokensVivosAsync(schoolId, ct);
        var eventosT = evo.ListarEventosAsync(schoolId, 25, ct);
        var rodadasT = evo.ListarRodadasAsync(schoolId, 8, ct);
        var ativosT = alunos.ContarAlunosAtivosAsync(schoolId, ct);
        var mapaT = evo.CarregarMapaAsync(schoolId, ct);
        await Task.WhenAll(cfgT, tokensT, eventosT, rodadasT, ativosT, mapaT);

        var cfgR = await cfgT;
        if (!cfgR.Ok)
        {
            return cfgR.PropagarFalha<object>();
        }

        var cfg = cfgR.Valor ?? new ConfigEscolaEvo { SchoolId = schoolId };
        var tokens = (await tokensT).Valor ?? [];
        var eventos = (await eventosT).Valor ?? [];
        var rodadas = (await rodadasT).Valor ?? [];

        var agora = tempo.GetUtcNow();
        var hoje = Relogio.HojeParede(tempo);
        var mesAtual = new DateOnly(hoje.Year, hoje.Month, 1);
        var corte = agora.AddHours(-24);
        var ultimas24h = eventos.Where(e => e.ReceivedAt >= corte).ToList();

        // O primeiro vivo é o vigente; o segundo, se houver, é o antigo na graça da rotação.
        var vigente = tokens.FirstOrDefault();
        var anterior = tokens.Skip(1).FirstOrDefault();

        var plus = cfg.ApiPlan == PlanosApi.Plus;

        return new Dictionary<string, object?>
        {
            ["configurada"] = cfg.TemCredencial,
            ["dns"] = cfg.EvoDns,
            ["apiBaseUrl"] = cfg.ApiBaseUrl,
            ["chaveUltimos4"] = cfg.ApiKeyLast4,
            ["chaveDesde"] = cfg.ApiKeySetAt,
            ["unidade"] = cfg.EvoBranchId is { } b
                ? new Dictionary<string, object?> { ["id"] = b, ["nome"] = cfg.EvoBranchName }
                : null,
            ["conexaoOk"] = cfg.ConnectionOk,
            ["conexaoEm"] = cfg.ConnectionCheckedAt,
            ["alunosVisiveis"] = cfg.ConnectionStudentsVisible,

            ["plano"] = cfg.ApiPlan,
            ["modoCatraca"] = cfg.AccessMode,
            ["polling"] = new Dictionary<string, object?>
            {
                ["intervaloMinutos"] = cfg.PollingIntervalMinutes,
                ["janelaInicio"] = cfg.PollingWindowStart.ToString("HH:mm", CultureInfo.InvariantCulture),
                ["janelaFim"] = cfg.PollingWindowEnd.ToString("HH:mm", CultureInfo.InvariantCulture),
                ["ultimaLeitura"] = cfg.LastPolledAt,
                ["lidoAte"] = cfg.LastEntriesReadUntil?.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                ["requisicoesPorDia"] = EstimarPollingPorDia(cfg),
            },

            ["catracaAtiva"] = cfg.TurnstileActive,
            ["presencaAutomaticaAtiva"] = cfg.AutoAttendanceActive,
            ["reconciliacaoAtiva"] = cfg.ReconciliationActive,
            ["pausadaEm"] = cfg.PausedAt,
            ["pausadaPorque"] = cfg.PausedReason,
            ["limiteDesativacaoPct"] = cfg.DeactivationLimitPct,

            ["grupos"] = cfg.ActivityGroupIds
                .Select((id, i) => new Dictionary<string, object?>
                {
                    ["id"] = id,
                    ["nome"] = i < cfg.ActivityGroupNames.Length ? cfg.ActivityGroupNames[i] : id.ToString(CultureInfo.InvariantCulture),
                })
                .ToList(),
            ["filtroIdadeAtivo"] = cfg.AgeFilterActive,
            ["filtroIdadeMaxima"] = cfg.AgeFilterMaxAge,
            ["ultimaConciliacao"] = cfg.LastReconciliationAt,
            ["ultimaVarreduraCompleta"] = cfg.LastFullSweepAt,

            ["cota"] = new Dictionary<string, object?>
            {
                ["dia"] = cfg.ApiCallsDayDate == hoje ? cfg.ApiCallsDay : 0,
                ["mes"] = cfg.ApiCallsMonthStart == mesAtual ? cfg.ApiCallsMonth : 0,
                ["limiteDia"] = plus ? PoliticaDeCota.PlusDia : null,
                ["limiteMes"] = plus ? PoliticaDeCota.PlusMes : null,
                ["oficialRequisicoes"] = cfg.ApiUsageHits,
                ["oficialEm"] = cfg.ApiUsageCheckedAt,
            },

            ["webhook"] = new Dictionary<string, object?>
            {
                ["tokenPrefixo"] = vigente?.TokenPrefix,
                ["tokenCriadoEm"] = vigente?.CreatedAt,
                ["gracaAte"] = anterior?.GraceUntil,
                ["registradoNaEvo"] = vigente?.EvoWebhookId is not null,
            },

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

            ["alunosNaAzulia"] = (await ativosT).Valor,
            ["alunosVinculados"] = (await mapaT).Valor?.Count ?? 0,
        };
    }

    /// <summary>Quantas leituras por dia o polling configurado faz — a tela mostra ao lado do intervalo.</summary>
    public static int EstimarPollingPorDia(ConfigEscolaEvo cfg)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        var minutos = (cfg.PollingWindowEnd - cfg.PollingWindowStart).TotalMinutes;
        return minutos <= 0 ? 0 : (int)Math.Floor(minutos / cfg.PollingIntervalMinutes) + 1;
    }
}
