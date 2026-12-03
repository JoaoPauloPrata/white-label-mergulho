using AzuliaEvo.Core;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Catraca;

namespace AzuliaEvo.Api.Workers;

/// <summary>
/// Lê a catraca das escolas em modo polling (plano Plus), cada uma no seu
/// intervalo e na sua janela de horário.
/// </summary>
/// <remarks>
/// Acorda a cada minuto, mas só lê a escola cujo intervalo venceu e que está
/// dentro da janela — é a configuração de cada escola que decide o gasto de cota,
/// não este relógio. Usa a prioridade <see cref="PrioridadeCota.Rotina"/>: para
/// antes do teto e deixa folga para a conciliação diária.
/// </remarks>
public sealed partial class PollingCatracaWorker(
    IServiceScopeFactory escopos,
    TimeProvider tempo,
    ILogger<PollingCatracaWorker> log) : BackgroundService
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
        var evo = escopo.ServiceProvider.GetRequiredService<IRepositorioEvo>();
        var polling = escopo.ServiceProvider.GetRequiredService<ServicoDePolling>();

        var escolas = await evo.ListarParaPollingAsync(ct);
        if (!escolas.Ok)
        {
            LogFalhaLista(log, escolas.Erro);
            return;
        }

        var parede = Relogio.AgoraParede(tempo);
        foreach (var cfg in escolas.Valor.Where(c => ServicoDePolling.DeveLer(c, parede, tempo.GetUtcNow())))
        {
            var r = await polling.LerAsync(cfg, PrioridadeCota.Rotina, ct);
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

    [LoggerMessage(LogLevel.Error, "Polling EVO: ciclo falhou")]
    private static partial void LogFalhaCiclo(ILogger log, Exception e);

    [LoggerMessage(LogLevel.Error, "Polling EVO: não foi possível listar as escolas: {Erro}")]
    private static partial void LogFalhaLista(ILogger log, string erro);

    [LoggerMessage(LogLevel.Warning, "Polling EVO {Escola}: {Erro}")]
    private static partial void LogFalhaLeitura(ILogger log, string escola, string? erro);

    [LoggerMessage(LogLevel.Information, "Polling EVO {Escola}: {Lidas} passagens lidas")]
    private static partial void LogLeitura(ILogger log, string escola, int lidas);
}
