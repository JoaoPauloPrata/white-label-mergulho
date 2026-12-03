using AzuliaEvo.Core.Evo;

namespace AzuliaEvo.Core.NextFit;

/// <summary>
/// Traduz os DTOs da Next Fit para o tipo que a conciliação já usa com a EVO e a
/// Tecnofit (<see cref="AlunoEvo"/>), para o <c>Planejador</c> ser o MESMO.
/// </summary>
/// <remarks>
/// <para>
/// <c>IdMember</c> é o <c>id</c> da pessoa (estável); <c>IdMemberMembership</c> é o
/// <c>id</c> do contrato do cliente (muda na renovação, só informativo — FUNC-33).
/// </para>
/// <para>
/// <b>O que é natação é escolhido por PLANO</b> (<c>ContratoBase</c>), não por
/// modalidade: o contrato do aluno traz <c>codigoModalidade</c>, mas a API não tem
/// endpoint que dê o nome da modalidade. O plano tem <c>descricao</c>, então é ele que
/// a escola marca na tela.
/// </para>
/// <para>
/// Decisões de vocabulário são <b>allowlist</b> (armadilha 1 do AGENTS.md): um status
/// fora da lista nunca vira aluno ativo.
/// </para>
/// </remarks>
public static class NextFitMapeador
{
    /// <summary>
    /// Situações do contrato do cliente que contam como matrícula vigente.
    /// </summary>
    /// <remarks>
    /// Das sete do swagger (<c>Ativo, Cancelado, Encerrado, Suspenso, Bloqueado,
    /// Agendado, Erro</c>) ficam de fora <c>Bloqueado</c> (o mesmo recorte da EVO e da
    /// Tecnofit), <c>Cancelado</c>, <c>Encerrado</c> e <c>Erro</c>. <c>Suspenso</c> entra
    /// — é o trancamento/férias, como <c>onLeave</c> na Tecnofit e "férias" na EVO.
    /// <c>Agendado</c> entra — já comprou e começa em breve, como <c>waitingStart</c>.
    /// Comparação feita depois de <see cref="EvoMapeador.Normalizar"/>.
    /// </remarks>
    internal static readonly HashSet<string> SituacoesVigentes = new(StringComparer.Ordinal)
    {
        "ativo",
        "suspenso",
        "agendado",
    };

    /// <summary>Os contratos do escopo, agrupados por cliente.</summary>
    public static Dictionary<long, List<NextFitContratoCliente>> ContratosPorCliente(
        IEnumerable<NextFitContratoCliente> contratos, IReadOnlySet<long> planosEmEscopo)
    {
        ArgumentNullException.ThrowIfNull(contratos);
        ArgumentNullException.ThrowIfNull(planosEmEscopo);

        return contratos
            .Where(c => c.CodigoCliente is > 0 && c.CodigoContratoBase is { } p && planosEmEscopo.Contains(p))
            .GroupBy(c => c.CodigoCliente!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());
    }

    /// <summary>
    /// Um cliente vira aluno da natação — ou <c>null</c>, se não tiver contrato num plano
    /// do escopo ou não puder ser identificado.
    /// </summary>
    /// <param name="contratosDoEscopo">Só os contratos do cliente nos planos marcados.</param>
    public static AlunoEvo? ParaAluno(NextFitPessoa pessoa, IReadOnlyList<NextFitContratoCliente> contratosDoEscopo)
    {
        ArgumentNullException.ThrowIfNull(pessoa);
        ArgumentNullException.ThrowIfNull(contratosDoEscopo);

        if (pessoa.Id is not { } id || id <= 0 || string.IsNullOrWhiteSpace(pessoa.Nome))
        {
            return null;
        }

        if (Escolher(contratosDoEscopo) is not { } contrato)
        {
            return null;
        }

        return new AlunoEvo
        {
            IdMember = id,
            IdMemberMembership = contrato.Id,
            Nome = pessoa.Nome.Trim(),
            Nascimento = EvoMapeador.LerData(pessoa.DataNascimento),
            Sexo = EvoMapeador.Normalizar(pessoa.Sexo) switch
            {
                "m" or "masculino" or "male" => "M",
                "f" or "feminino" or "female" => "F",
                _ => null,
            },
            // Sem responsável por enquanto (decisão do dono, 2026-12-02): o telefone e o
            // e-mail são os do próprio cadastro, e o nome do responsável é o placeholder.
            Telefone = Telefone(pessoa.DddFone, pessoa.Fone),
            Email = string.IsNullOrWhiteSpace(pessoa.Email) ? null : pessoa.Email.Trim(),
            Ativo = Vigente(contrato),
            InicioContrato = EvoMapeador.LerData(contrato.DataInicio),
        };
    }

    /// <summary>
    /// O contrato que descreve o aluno. Prefere um vigente (o de início mais recente);
    /// sem vigente, o encerrado mais recente — quem tem um contrato de natação encerrado
    /// e outro em dia é lido pelo que está em dia.
    /// </summary>
    internal static NextFitContratoCliente? Escolher(IReadOnlyList<NextFitContratoCliente> contratos) =>
        contratos
            .OrderByDescending(Vigente)
            .ThenByDescending(c => EvoMapeador.LerData(c.DataInicio) ?? DateOnly.MinValue)
            .ThenByDescending(c => c.Id ?? 0)
            .FirstOrDefault();

    internal static bool Vigente(NextFitContratoCliente contrato) =>
        SituacoesVigentes.Contains(EvoMapeador.Normalizar(contrato.Status));

    /// <summary>
    /// DDD e número juntos, só dígitos. Sem dígitos suficientes para um número com DDD,
    /// nulo — e o aluno entra com o placeholder.
    /// </summary>
    internal static string? Telefone(string? ddd, string? fone)
    {
        var digitosFone = Digitos(fone);
        if (digitosFone.Length == 0)
        {
            return null;
        }

        var completo = digitosFone.Length >= 10 ? digitosFone : Digitos(ddd) + digitosFone;
        return completo.Length is >= 10 and <= 13 ? completo : null;

        static string Digitos(string? s) => string.Concat((s ?? string.Empty).Where(char.IsAsciiDigit));
    }
}
