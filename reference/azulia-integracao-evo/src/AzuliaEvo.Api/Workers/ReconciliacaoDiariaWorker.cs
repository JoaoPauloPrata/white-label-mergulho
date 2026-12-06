using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Conciliacao;
using Cronos;

namespace AzuliaEvo.Api.Workers;

/// <summary>
/// A conciliação diária — o equivalente do cron <c>pacto-reconciliacao-diaria</c>,
/// rodando aqui em vez de pg_cron + Edge Function.
/// </summary>
/// <remarks>
/// <para>
/// Mesmo horário da Pacto por padrão (<c>20 3 * * *</c> em UTC). Escola por escola,
/// <b>em sequência</b>: nada de varredura agressiva, e uma academia falhar não
/// impede as demais.
/// </para>
/// <para>
/// <b>Incremental nos dias comuns, completa uma vez por semana.</b> A incremental
/// (só quem mudou desde a última rodada) é o que faz a conciliação caber no plano
/// Plus — mas ela não enxerga quem SUMIU. Só a completa desativa por ausência.
/// </para>
/// </remarks>
public sealed partial class ReconciliacaoDiariaWorker(
    IServiceScopeFactory escopos,
    IConfiguration config,
    TimeProvider tempo,
    ILogger<ReconciliacaoDiariaWorker> log) : BackgroundService
{
    /// <summary>Intervalo entre varreduras completas.</summary>
    internal static readonly TimeSpan IntervaloCompleta = TimeSpan.FromDays(6.5);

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
        var evo = escopo.ServiceProvider.GetRequiredService<IRepositorioEvo>();
        var servico = escopo.ServiceProvider.GetRequiredService<ServicoDeSincronizacao>();

        var escolas = await evo.ListarParaReconciliacaoAsync(ct);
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

            var completa = cfg.LastFullSweepAt is not { } ultima || tempo.GetUtcNow() - ultima >= IntervaloCompleta;
            var modo = completa ? ModoRodada.Completa : ModoRodada.Incremental;

            try
            {
                var r = await servico.ExecutarAsync(cfg.SchoolId, modo, criadoPor: null, ct);
                LogRodada(log, cfg.Schools?.Name ?? cfg.SchoolId.ToString(), modo.ToString(), r.Status, r.Requisicoes, r.Mensagem);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFalhaEscola(log, cfg.SchoolId, e);
            }
        }
    }

    [LoggerMessage(LogLevel.Information, "Conciliação EVO agendada: {Cron} (UTC)")]
    private static partial void LogAgendado(ILogger log, string cron);

    [LoggerMessage(LogLevel.Error, "Conciliação EVO: não foi possível listar as escolas: {Erro}")]
    private static partial void LogFalhaLista(ILogger log, string erro);

    [LoggerMessage(LogLevel.Information, "Conciliação EVO {Escola} ({Modo}): {Status}, {Requisicoes} requisições. {Mensagem}")]
    private static partial void LogRodada(ILogger log, string escola, string modo, string status, int requisicoes, string? mensagem);

    [LoggerMessage(LogLevel.Error, "Conciliação EVO da escola {Escola} falhou")]
    private static partial void LogFalhaEscola(ILogger log, Guid escola, Exception e);
}
