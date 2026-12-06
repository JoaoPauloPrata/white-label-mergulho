namespace AzuliaEvo.Core;

/// <summary>
/// O relógio de parede das academias.
/// </summary>
/// <remarks>
/// A EVO fala em hora local da academia, sem fuso; <c>class_schedules.start_time</c>
/// também. As duas pontas são hora de parede, e é como hora de parede que elas
/// são comparadas. Este tipo é o ÚNICO lugar que converte "agora" (UTC) para a
/// parede — e só para decidir janelas de leitura, nunca para reinterpretar uma
/// hora que veio da EVO.
/// </remarks>
public static class Relogio
{
    /// <summary>Fuso das academias atendidas hoje. A EVO conta a cota no mesmo fuso.</summary>
    public static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static DateTime AgoraParede(TimeProvider tempo)
    {
        ArgumentNullException.ThrowIfNull(tempo);
        return DateTime.SpecifyKind(
            TimeZoneInfo.ConvertTimeFromUtc(tempo.GetUtcNow().UtcDateTime, Fuso),
            DateTimeKind.Unspecified);
    }

    public static DateOnly HojeParede(TimeProvider tempo) => DateOnly.FromDateTime(AgoraParede(tempo));
}

/// <summary>Para que serve a requisição — decide quanto da cota ela pode usar.</summary>
public enum PrioridadeCota
{
    /// <summary>Ação do admin e conciliação diária. Pode ir quase até o limite.</summary>
    Essencial,

    /// <summary>Polling da catraca. Para antes, deixando folga para o essencial.</summary>
    Rotina,
}

/// <summary>Limites por plano da API EVO.</summary>
public static class PoliticaDeCota
{
    /// <summary>Plano Plus: 100 requisições/dia e 1.000/mês (documentação da EVO).</summary>
    public const int PlusDia = 100;

    public const int PlusMes = 1000;

    /// <summary>
    /// Os limites que <c>evo_reservar_requisicoes</c> deve aplicar. Nulo = sem teto
    /// (Pro é cobrado por requisição: o controle é de custo, não de bloqueio).
    /// </summary>
    /// <remarks>
    /// No Plus, o polling para em 80/dia e 850/mês. As 20 diárias e 150 mensais que
    /// sobram ficam para a conciliação e para o admin — é o que garante que a
    /// catraca nunca impeça a rodada diária de rodar.
    /// </remarks>
    public static (int? Dia, int? Mes) Limites(string plano, PrioridadeCota prioridade) =>
        (plano, prioridade) switch
        {
            ("plus", PrioridadeCota.Rotina) => (80, 850),
            ("plus", PrioridadeCota.Essencial) => (PlusDia - 2, PlusMes - 5),
            _ => (null, null),
        };
}
