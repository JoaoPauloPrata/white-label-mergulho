using AzuliaEvo.Core;
using AzuliaEvo.Core.Conciliacao;
using AzuliaEvo.Core.Tecnofit;
using Cronos;

namespace AzuliaEvo.Api.Workers;

/// <summary>
/// A conciliação diária da Tecnofit — o espelho de <see cref="ReconciliacaoDiariaWorker"/>,
/// no mesmo horário (<c>RECONCILIACAO_CRON</c>).
/// </summary>
/// <remarks>
/// Escola por escola, <b>em sequência</b>: as escolas dividem o limite por IP da
/// Tecnofit, e uma academia falhar não impede as demais. Toda rodada é completa —
/// a Tecnofit não tem "alterados desde" (ver <see cref="ServicoDeSincronizacaoTecnofit"/>).
/// </remarks>
public sealed partial class ReconciliacaoTecnofitWorker(
    IServiceScopeFactory escopos,
    IConfiguration config,
    TimeProvider tempo,
    ILogger<ReconciliacaoTecnofitWorker> log) : BackgroundService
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
        var repo = escopo.ServiceProvider.GetRequiredService<IRepositorioTecnofit>();
        var servico = escopo.ServiceProvider.GetRequiredService<ServicoDeSincronizacaoTecnofit>();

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

    [LoggerMessage(LogLevel.Information, "Conciliação Tecnofit agendada: {Cron} (UTC)")]
    private static partial void LogAgendado(ILogger log, string cron);

    [LoggerMessage(LogLevel.Error, "Conciliação Tecnofit: não foi possível listar as escolas: {Erro}")]
    private static partial void LogFalhaLista(ILogger log, string erro);

    [LoggerMessage(LogLevel.Information, "Conciliação Tecnofit {Escola}: {Status}, {Requisicoes} requisições. {Mensagem}")]
    private static partial void LogRodada(ILogger log, string escola, string status, int requisicoes, string? mensagem);

    [LoggerMessage(LogLevel.Error, "Conciliação Tecnofit da escola {Escola} falhou")]
    private static partial void LogFalhaEscola(ILogger log, Guid escola, Exception e);
}

/// <summary>
/// Lê a catraca das escolas Tecnofit, cada uma no seu intervalo e na sua janela de
/// horário — o espelho de <see cref="PollingCatracaWorker"/>.
/// </summary>
public sealed partial class PollingCatracaTecnofitWorker(
    IServiceScopeFactory escopos,
    TimeProvider tempo,
    ILogger<PollingCatracaTecnofitWorker> log) : BackgroundService
{
    private static readonly TimeSpan Ciclo = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var relogio = new PeriodicTimer(Ciclo, tempo);

        while (await relogio.WaitForNextTickAsync(ct))
        {
            try
            {
                await CicloAsync(ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFalhaCiclo(log, e);
            }
        }
    }

    internal async Task CicloAsync(CancellationToken ct)
    {
        await using var escopo = escopos.CreateAsyncScope();
        var repo = escopo.ServiceProvider.GetRequiredService<IRepositorioTecnofit>();
        var polling = escopo.ServiceProvider.GetRequiredService<ServicoDePollingTecnofit>();

        var escolas = await repo.ListarParaPollingAsync(ct);
        if (!escolas.Ok)
        {
            LogFalhaLista(log, escolas.Erro);
            return;
        }

        var parede = Relogio.AgoraParede(tempo);
        foreach (var cfg in escolas.Valor.Where(c => ServicoDePollingTecnofit.DeveLer(c, parede, tempo.GetUtcNow())))
        {
            var r = await polling.LerAsync(cfg, ct);
            if (!r.Ok)
            {
                LogFalhaLeitura(log, cfg.Schools?.Name ?? cfg.SchoolId.ToString(), r.Erro);
            }
            else if (r.Lidas > 0)
            {
                LogLeitura(log, cfg.Schools?.Name ?? cfg.SchoolId.ToString(), r.Lidas);
            }
        }
    }

    [LoggerMessage(LogLevel.Error, "Polling Tecnofit: ciclo falhou")]
    private static partial void LogFalhaCiclo(ILogger log, Exception e);

    [LoggerMessage(LogLevel.Error, "Polling Tecnofit: não foi possível listar as escolas: {Erro}")]
    private static partial void LogFalhaLista(ILogger log, string erro);

    [LoggerMessage(LogLevel.Warning, "Polling Tecnofit {Escola}: {Erro}")]
    private static partial void LogFalhaLeitura(ILogger log, string escola, string? erro);

    [LoggerMessage(LogLevel.Information, "Polling Tecnofit {Escola}: {Lidas} passagens lidas")]
    private static partial void LogLeitura(ILogger log, string escola, int lidas);
}
