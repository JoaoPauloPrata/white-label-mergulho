using AzuliaEvo.Core.Conciliacao;
using AzuliaEvo.Core.NextFit;
using Cronos;

namespace AzuliaEvo.Api.Workers;

/// <summary>
/// A conciliação diária da Next Fit — o espelho de <see cref="ReconciliacaoTecnofitWorker"/>,
/// no mesmo horário (<c>RECONCILIACAO_CRON</c>). Não há worker de catraca: a API
/// Pública da Next Fit não tem acessos.
/// </summary>
/// <remarks>
/// Escola por escola, <b>em sequência</b>: uma academia falhar não impede as demais.
/// Toda rodada é completa (ver <see cref="ServicoDeSincronizacaoNextFit"/>).
/// </remarks>
public sealed partial class ReconciliacaoNextFitWorker(
    IServiceScopeFactory escopos,
    IConfiguration config,
    TimeProvider tempo,
    ILogger<ReconciliacaoNextFitWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var cron = CronExpression.Parse(config["RECONCILIACAO_CRON"] ?? "20 3 * * *");
        LogAgendado(log, cron.ToString());

        while (!ct.IsCancellationRequested)
        {
            var agora = tempo.GetUtcNow();
            var proxima = cron.GetNextOccurrence(agora.UtcDateTime, TimeZoneInfo.Utc);
            if (proxima is null)
            {
                return;
            }

            await Task.Delay(proxima.Value - agora.UtcDateTime, tempo, ct);
            await RodarTodasAsync(ct);
        }
    }

    internal async Task RodarTodasAsync(CancellationToken ct)
    {
        await using var escopo = escopos.CreateAsyncScope();
        var repo = escopo.ServiceProvider.GetRequiredService<IRepositorioNextFit>();
        var servico = escopo.ServiceProvider.GetRequiredService<ServicoDeSincronizacaoNextFit>();

        var escolas = await repo.ListarParaReconciliacaoAsync(ct);
        if (!escolas.Ok)
        {
            LogFalhaLista(log, escolas.Erro);
            return;
        }

        foreach (var cfg in escolas.Valor)
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            try
            {
                var r = await servico.ExecutarAsync(cfg.SchoolId, ModoRodada.Completa, criadoPor: null, ct);
                LogRodada(log, cfg.Schools?.Name ?? cfg.SchoolId.ToString(), r.Status, r.Requisicoes, r.Mensagem);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFalhaEscola(log, cfg.SchoolId, e);
            }
        }
    }

    [LoggerMessage(LogLevel.Information, "Conciliação Next Fit agendada: {Cron} (UTC)")]
    private static partial void LogAgendado(ILogger log, string cron);

    [LoggerMessage(LogLevel.Error, "Conciliação Next Fit: não foi possível listar as escolas: {Erro}")]
    private static partial void LogFalhaLista(ILogger log, string erro);

    [LoggerMessage(LogLevel.Information, "Conciliação Next Fit {Escola}: {Status}, {Requisicoes} requisições. {Mensagem}")]
    private static partial void LogRodada(ILogger log, string escola, string status, int requisicoes, string? mensagem);

    [LoggerMessage(LogLevel.Error, "Conciliação Next Fit da escola {Escola} falhou")]
    private static partial void LogFalhaEscola(ILogger log, Guid escola, Exception e);
}
