using System.Text.RegularExpressions;

namespace AzuliaEvo.Core.Tecnofit;

/// <summary>
/// Segura as requisições à Tecnofit abaixo do limite documentado, que é POR IP:
/// 100 por minuto em cada endpoint e 200 por minuto na API inteira.
/// </summary>
/// <remarks>
/// <para>
/// Por IP quer dizer que <b>todas as escolas</b> desta API dividem o mesmo limite —
/// a máquina do Fly sai por um IP só. Por isso o limitador é um singleton, e não
/// um contador por escola como a cota da EVO.
/// </para>
/// <para>
/// Fica com folga (90 e 180) porque o relógio da Tecnofit e o nosso não estão
/// alinhados: uma janela deslizante nossa de 60 s pode cair em dois minutos dela.
/// Um 429 que escape mesmo assim é tratado no cliente, com espera e nova tentativa.
/// </para>
/// <para>
/// "Endpoint" é o caminho sem os ids: <c>/v1/customers/12/contracts</c> e
/// <c>/v1/customers/13/contracts</c> contam juntos. É a leitura mais conservadora
/// da documentação, que não diz como conta.
/// </para>
/// </remarks>
public sealed partial class LimitadorTecnofit(TimeProvider tempo, int porEndpoint = 90, int global = 180)
{
    internal static readonly TimeSpan Janela = TimeSpan.FromMinutes(1);

    private readonly object _trava = new();
    private readonly Queue<DateTimeOffset> _global = new();
    private readonly Dictionary<string, Queue<DateTimeOffset>> _porEndpoint = new(StringComparer.Ordinal);

    /// <summary>Espera até a requisição caber nos dois limites e a registra.</summary>
    public async Task AguardarAsync(string caminho, CancellationToken ct)
    {
        var chave = Modelo(caminho);

        while (true)
        {
            TimeSpan espera;
            lock (_trava)
            {
                var agora = tempo.GetUtcNow();
                var fila = _porEndpoint.TryGetValue(chave, out var f) ? f : _porEndpoint[chave] = new Queue<DateTimeOffset>();
                Limpar(_global, agora);
                Limpar(fila, agora);

                if (_global.Count < global && fila.Count < porEndpoint)
                {
                    _global.Enqueue(agora);
                    fila.Enqueue(agora);
                    return;
                }

                var liberaGlobal = _global.Count >= global ? _global.Peek() + Janela - agora : TimeSpan.Zero;
                var liberaEndpoint = fila.Count >= porEndpoint ? fila.Peek() + Janela - agora : TimeSpan.Zero;
                espera = liberaGlobal > liberaEndpoint ? liberaGlobal : liberaEndpoint;
            }

            await Task.Delay(espera > TimeSpan.Zero ? espera : TimeSpan.FromMilliseconds(10), tempo, ct);
        }
    }

    private static void Limpar(Queue<DateTimeOffset> fila, DateTimeOffset agora)
    {
        while (fila.Count > 0 && agora - fila.Peek() >= Janela)
        {
            fila.Dequeue();
        }
    }

    /// <summary><c>v1/customers/12/contracts?page=2</c> → <c>/v1/customers/{id}/contracts</c>.</summary>
    internal static string Modelo(string caminho)
    {
        var i = caminho.IndexOf('?', StringComparison.Ordinal);
        var semQuery = i < 0 ? caminho : caminho[..i];
        return "/" + IdRegex().Replace(semQuery.Trim('/'), "{id}");
    }

    [GeneratedRegex(@"(?<=^|/)\d+(?=/|$)")]
    private static partial Regex IdRegex();
}
