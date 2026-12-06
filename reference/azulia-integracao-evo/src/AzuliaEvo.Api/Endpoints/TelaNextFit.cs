using AzuliaEvo.Core;
using AzuliaEvo.Core.NextFit;

namespace AzuliaEvo.Api.Endpoints;

/// <summary>
/// O estado da integração Next Fit de uma escola, no formato que
/// <c>/integracao-nextfit</c> desenha. O espelho de <see cref="TelaTecnofit"/>, sem
/// catraca e sem unidade.
/// </summary>
/// <remarks>
/// <b>A credencial não sai daqui</b> — só os quatro últimos caracteres da Api Key e a
/// data.
/// </remarks>
public static class TelaNextFit
{
    public static async Task<Resultado<object>> MontarAsync(Guid schoolId, IRepositorioNextFit repo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(repo);

        var cfgT = repo.ObterConfigAsync(schoolId, ct);
        var rodadasT = repo.ListarRodadasAsync(schoolId, 8, ct);
        var ativosT = repo.ContarAlunosAtivosAsync(schoolId, ct);
        var mapaT = repo.CarregarMapaAsync(schoolId, ct);
        await Task.WhenAll(cfgT, rodadasT, ativosT, mapaT);

        var cfgR = await cfgT;
        if (!cfgR.Ok)
        {
            return cfgR.PropagarFalha<object>();
        }

        var cfg = cfgR.Valor ?? new ConfigEscolaNextFit { SchoolId = schoolId };
        var rodadas = (await rodadasT).Valor ?? [];
        var emAndamento = rodadas.FirstOrDefault(r => r.Status == "running" && ServicoDeSincronizacaoNextFit.Progresso(r.Id) is not null);

        return new Dictionary<string, object?>
        {
            ["configurada"] = cfg.TemCredencial,
            ["apiBaseUrl"] = cfg.ApiBaseUrl,
            ["chaveUltimos4"] = cfg.ApiKeyLast4,
            ["chaveDesde"] = cfg.ApiKeySetAt,
            ["conexaoOk"] = cfg.ConnectionOk,
            ["conexaoEm"] = cfg.ConnectionCheckedAt,
            ["alunosVisiveis"] = cfg.ConnectionStudentsVisible,

            ["reconciliacaoAtiva"] = cfg.ReconciliationActive,
            ["pausadaEm"] = cfg.PausedAt,
            ["pausadaPorque"] = cfg.PausedReason,
            ["limiteDesativacaoPct"] = cfg.DeactivationLimitPct,

            ["planos"] = cfg.ContractBaseIds
                .Select((id, i) => new Dictionary<string, object?>
                {
                    ["id"] = id,
                    ["nome"] = i < cfg.ContractBaseNames.Length ? cfg.ContractBaseNames[i] : id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                })
                .ToList(),
            ["filtroIdadeAtivo"] = cfg.AgeFilterActive,
            ["filtroIdadeMaxima"] = cfg.AgeFilterMaxAge,
            ["ultimaConciliacao"] = cfg.LastReconciliationAt,
            ["ultimaVarreduraCompleta"] = cfg.LastFullSweepAt,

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
                    ["progresso"] = ServicoDeSincronizacaoNextFit.Progresso(emAndamento.Id),
                },

            ["alunosNaAzulia"] = (await ativosT).Valor,
            ["alunosVinculados"] = (await mapaT).Valor?.Count ?? 0,
        };
    }
}
