namespace AzuliaEvo.Core.Evo;

/// <summary>Por que uma passagem não vale como chegada à aula. Vai inteiro para o log.</summary>
public enum VereditoAcesso
{
    /// <summary>A passagem vale.</summary>
    Liberado,

    /// <summary>A catraca bloqueou (inadimplência, plano, contrato vencido…).</summary>
    Bloqueado,

    /// <summary>É saída, não chegada.</summary>
    Saida,

    /// <summary>Prospect, funcionário ou passagem sem pessoa — não é aluno.</summary>
    NaoEhAluno,

    /// <summary>
    /// Texto que esta integração ainda não conhece. Não vira presença e não vira
    /// recusa silenciosa: vai ao log com o valor cru, para alguém ler e decidir.
    /// </summary>
    VocabularioDesconhecido,
}

/// <summary>
/// Decide se uma passagem na catraca da EVO conta como chegada à aula.
/// </summary>
/// <remarks>
/// <para>
/// <b>Allowlist, e isso não é estilo.</b> Na Pacto o código fazia
/// <c>situacao !== "liberado"</c>, a catraca mandava <c>"Acesso autorizado"</c>, e
/// 695 passagens autorizadas foram recusadas sem ninguém perceber. Aqui, o que não
/// está na lista cai em <see cref="VereditoAcesso.VocabularioDesconhecido"/> com o
/// texto cru — nunca vira presença, nunca vira recusa silenciosa.
/// </para>
/// <para>
/// <b>As listas nascem com palpites.</b> O swagger da EVO não enumera
/// <c>entryAction</c>, <c>entryType</c> nem <c>blockReason</c>. A fase de escuta
/// (catraca ligada, presença automática desligada) mostra o vocabulário real no
/// log. Quando aparecer termo novo, <b>acrescente aqui</b> — não troque por
/// comparação solta.
/// </para>
/// </remarks>
public static class AcessosLiberados
{
    /// <summary>Valores (normalizados) de sentido que significam "entrou".</summary>
    internal static readonly HashSet<string> Entradas = new(StringComparer.Ordinal)
    {
        "entry",
        "entrada",
        "in",
        "e",
        "liberado",
        "acesso liberado",
        "acesso autorizado",
    };

    /// <summary>Valores (normalizados) que significam "saiu". Reconhecidos para recusar com o motivo certo.</summary>
    internal static readonly HashSet<string> Saidas = new(StringComparer.Ordinal)
    {
        "exit",
        "saida",
        "out",
        "s",
    };

    /// <param name="acesso">A passagem, com os textos da EVO intactos.</param>
    /// <param name="detalhe">O texto cru que motivou o veredito, para o log.</param>
    public static VereditoAcesso Avaliar(AcessoEvo acesso, out string detalhe)
    {
        ArgumentNullException.ThrowIfNull(acesso);

        // 1) Bloqueio vence tudo: a catraca não deixou passar.
        if (acesso.MotivoBloqueio is { } bloqueio)
        {
            detalhe = $"bloqueado pela catraca: \"{bloqueio}\"";
            return VereditoAcesso.Bloqueado;
        }

        // 2) Tem de ser um ALUNO. `/entries` devolve prospect e funcionário com
        //    idMember nulo. Marcar presença para visitante é o espelho do defeito
        //    que criou 451 alunos indevidos na Pacto.
        if (acesso.IdMember is null)
        {
            detalhe = acesso.EhVisitanteOuFuncionario
                ? "passagem de visitante ou funcionário — não é aluno"
                : "passagem sem idMember — não é aluno";
            return VereditoAcesso.NaoEhAluno;
        }

        // 3) Entrada, não saída.
        if (acesso.Sentido is not { } bruto)
        {
            detalhe = "passagem sem indicação de entrada ou saída";
            return VereditoAcesso.VocabularioDesconhecido;
        }

        var sentido = EvoMapeador.Normalizar(bruto);

        if (Saidas.Contains(sentido))
        {
            detalhe = $"\"{bruto}\" é saída";
            return VereditoAcesso.Saida;
        }

        if (!Entradas.Contains(sentido))
        {
            detalhe = $"\"{bruto}\" não está na lista de entradas conhecidas";
            return VereditoAcesso.VocabularioDesconhecido;
        }

        detalhe = $"entrada (\"{bruto}\")";
        return VereditoAcesso.Liberado;
    }
}
