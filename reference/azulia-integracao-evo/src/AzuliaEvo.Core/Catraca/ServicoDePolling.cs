using System.Text.Json;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Evo;

namespace AzuliaEvo.Core.Catraca;

public sealed record ResultadoLeitura
{
    public bool Ok { get; init; }

    public string? Erro { get; init; }

    public int Lidas { get; init; }

    public Dictionary<string, int> PorStatus { get; init; } = [];

    public DateTime? De { get; init; }

    public DateTime? Ate { get; init; }
}

/// <summary>
/// Lê a catraca da EVO por polling (<c>GET /api/v1/entries</c>) — o caminho do plano
/// Plus, que não tem webhook.
/// </summary>
/// <remarks>
/// <para>
/// A janela de leitura é em hora de PAREDE da academia, desde a marca-d'água
/// (<c>last_entries_read_until</c>) com 10 minutos de sobreposição: uma passagem
/// registrada na EVO com atraso ainda é pega na leitura seguinte. A repetição que a
/// sobreposição causa é barrada pela chave de passagem.
/// </para>
/// <para>
/// A marca-d'água só avança se a leitura inteira deu certo. Falhou no meio, a
/// próxima relê a mesma janela.
/// </para>
/// </remarks>
public sealed class ServicoDePolling(
    IRepositorioEvo evo,
    IFabricaClienteEvo fabrica,
    ProcessadorDeAcesso processador,
    TimeProvider tempo)
{
    internal static readonly TimeSpan Sobreposicao = TimeSpan.FromMinutes(10);

    /// <summary>Depois de um fim de semana sem leitura, não voltar mais que isto.</summary>
    internal static readonly TimeSpan JanelaMaxima = TimeSpan.FromDays(3);

    public async Task<ResultadoLeitura> LerAsync(ConfigEscolaEvo cfg, PrioridadeCota prioridade, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(cfg);

        var ate = Relogio.AgoraParede(tempo);
        var de = cfg.LastEntriesReadUntil is { } marca
            ? marca - Sobreposicao
            : ate - TimeSpan.FromMinutes(cfg.PollingIntervalMinutes);
        if (ate - de > JanelaMaxima)
        {
            de = ate - JanelaMaxima;
        }

        var clienteR = await fabrica.CriarAsync(cfg, prioridade, ct);
        if (!clienteR.Ok)
        {
            return new ResultadoLeitura { Erro = clienteR.Erro, De = de, Ate = ate };
        }

        var entradas = await clienteR.Valor.ListarAcessosAsync(de, ate, ct);

        // Registrar a tentativa mesmo em falha: é o que a tela mostra como "última leitura".
        if (!entradas.Ok)
        {
            await evo.AtualizarConfigAsync(cfg.SchoolId, new Dictionary<string, object?> { ["last_polled_at"] = tempo.GetUtcNow() }, ct);
            return new ResultadoLeitura { Erro = entradas.Erro, De = de, Ate = ate };
        }

        var porStatus = new Dictionary<string, int>();
        var acessos = entradas.Valor
            .Select(e => (Entrada: e, Acesso: EvoMapeador.ParaAcesso(e)))
            .OrderBy(x => x.Acesso?.Data).ThenBy(x => x.Acesso?.Hora)
            .ToList();

        foreach (var (entrada, acesso) in acessos)
        {
            string status;
            var corpo = JsonSerializer.SerializeToElement(entrada);

            if (acesso is null)
            {
                await evo.RegistrarEventoAsync(
                    new EventoEvo
                    {
                        SchoolId = cfg.SchoolId,
                        Origin = OrigensAcesso.Polling,
                        EventType = "entry",
                        ExternalId = entrada.IdMember?.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        StudentName = entrada.NameMember,
                        Status = StatusEvento.Erro,
                        Detail = $"passagem sem data legível (\"{entrada.Date}\")",
                    },
                    corpo,
                    ct);
                status = StatusEvento.Erro;
            }
            else
            {
                status = await processador.ProcessarAsync(cfg, acesso, OrigensAcesso.Polling, null, corpo, ct);
            }

            porStatus[status] = porStatus.TryGetValue(status, out var n) ? n + 1 : 1;
        }

        await evo.AtualizarConfigAsync(
            cfg.SchoolId,
            new Dictionary<string, object?>
            {
                ["last_entries_read_until"] = ate.ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                ["last_polled_at"] = tempo.GetUtcNow(),
            },
            ct);

        return new ResultadoLeitura { Ok = true, Lidas = acessos.Count, PorStatus = porStatus, De = de, Ate = ate };
    }

    /// <summary>
    /// Se esta escola deve ser lida agora: dentro da janela de horário e com o
    /// intervalo vencido desde a última leitura.
    /// </summary>
    public static bool DeveLer(ConfigEscolaEvo cfg, DateTime agoraParede, DateTimeOffset agoraUtc)
    {
        ArgumentNullException.ThrowIfNull(cfg);

        var hora = TimeOnly.FromDateTime(agoraParede);
        if (hora < cfg.PollingWindowStart || hora > cfg.PollingWindowEnd)
        {
            return false;
        }

        return cfg.LastPolledAt is not { } ultima ||
               agoraUtc - ultima >= TimeSpan.FromMinutes(cfg.PollingIntervalMinutes);
    }
}
