using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AzuliaEvo.Core.Evo;

/// <summary>Um aluno da natação como a EVO o descreve, já normalizado.</summary>
public sealed record AlunoEvo
{
    /// <summary>A PESSOA na EVO. Sobrevive à renovação — é a identidade.</summary>
    public required long IdMember { get; init; }

    /// <summary>O contrato. Muda na renovação; só informativo (FUNC-33).</summary>
    public long? IdMemberMembership { get; init; }

    public required string Nome { get; init; }

    public DateOnly? Nascimento { get; init; }

    /// <summary>"M", "F" ou nulo — nunca um palpite.</summary>
    public string? Sexo { get; init; }

    public string? ResponsavelNome { get; init; }

    public string? Telefone { get; init; }

    public string? Email { get; init; }

    /// <summary>Se o contrato de natação está vigente.</summary>
    public required bool Ativo { get; init; }

    /// <summary>Início do contrato de natação — vira a data de matrícula.</summary>
    public DateOnly? InicioContrato { get; init; }
}

/// <summary>Uma passagem na catraca, com os textos da EVO intactos.</summary>
public sealed record AcessoEvo
{
    public long? IdMember { get; init; }

    public string? Nome { get; init; }

    /// <summary>Data de parede da academia. Nunca passou por UTC.</summary>
    public required DateOnly Data { get; init; }

    /// <summary>Hora de parede da academia. Nunca passou por UTC.</summary>
    public required TimeOnly Hora { get; init; }

    /// <summary><c>entryAction</c> (ou <c>entryType</c> na falta dele), cru.</summary>
    public string? Sentido { get; init; }

    /// <summary><c>entryType</c>, cru.</summary>
    public string? Tipo { get; init; }

    public string? MotivoBloqueio { get; init; }

    public string? Coletor { get; init; }

    /// <summary>Se a passagem é de prospect ou funcionário (idMember nulo nesses casos).</summary>
    public bool EhVisitanteOuFuncionario { get; init; }

    /// <summary>
    /// Chave estável da passagem: pessoa + instante de parede + catraca. O polling
    /// relê janelas sobrepostas, e é esta chave que impede gravar a mesma passagem
    /// duas vezes.
    /// </summary>
    public required string Chave { get; init; }
}

/// <summary>
/// Traduz os DTOs da EVO para a integração. O resto do código não sabe o que é
/// um <c>idMember</c> cru nem um <c>membershipStatus</c> localizado.
/// </summary>
public static partial class EvoMapeador
{
    /// <summary>
    /// Situações de contrato que contam como matrícula ativa.
    /// </summary>
    /// <remarks>
    /// <b>Allowlist</b>, pelo mesmo motivo da catraca: o campo vem localizado pela
    /// cultura do request, e é melhor um aluno ativo aparecer como "ignorado" na
    /// prévia (visível, corrigível) do que um inativo virar aluno em silêncio.
    /// Comparação feita depois de <see cref="Normalizar"/> (minúsculas, sem acento).
    /// </remarks>
    internal static readonly HashSet<string> SituacoesAtivas = new(StringComparer.Ordinal)
    {
        "active",
        "ativo",
        "ativa",
        "on vacation",
        "vacation",
        "ferias",
        "em ferias",
        "vip",
    };

    /// <summary>
    /// Resolve "a academia marcou estes grupos de atividade" para "estes planos".
    /// É o equivalente da cascata modalidade → turma → aluno da Pacto, numa
    /// chamada só.
    /// </summary>
    public static HashSet<long> PlanosDosGrupos(IEnumerable<EvoPlano> planos, IReadOnlyCollection<long> grupos)
    {
        ArgumentNullException.ThrowIfNull(planos);
        ArgumentNullException.ThrowIfNull(grupos);

        var alvo = grupos.ToHashSet();
        var resultado = new HashSet<long>();

        foreach (var plano in planos)
        {
            if (plano.IdMembership is not { } id || plano.ActivitiesGroups is null)
            {
                continue;
            }

            if (plano.ActivitiesGroups.Any(g => g.IdGroupActivity is { } idGrupo && alvo.Contains(idGrupo)))
            {
                resultado.Add(id);
            }
        }

        return resultado;
    }

    /// <summary>O catálogo do picker: atividades agrupadas pelo grupo, que é como a academia pensa.</summary>
    public static IReadOnlyList<EvoGrupo> GruposDoCatalogo(IEnumerable<EvoAtividade> atividades)
    {
        ArgumentNullException.ThrowIfNull(atividades);

        return atividades
            .Where(a => a.IdActivityGroup is > 0 && !string.IsNullOrWhiteSpace(a.ActivityGroup) && a.Inactive != true)
            .GroupBy(a => a.IdActivityGroup!.Value)
            .Select(g => new EvoGrupo(g.Key, g.First().ActivityGroup!.Trim(), g.Count()))
            .OrderBy(g => g.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Um membro da EVO vira aluno da natação — ou <c>null</c>, se não tiver
    /// contrato num plano do escopo ou não puder ser identificado.
    /// </summary>
    public static AlunoEvo? ParaAluno(EvoMembro membro, IReadOnlySet<long> planosEmEscopo)
    {
        ArgumentNullException.ThrowIfNull(membro);
        ArgumentNullException.ThrowIfNull(planosEmEscopo);

        if (membro.IdMember is not { } idMember || idMember <= 0)
        {
            return null;
        }

        var contrato = ContratoEmEscopo(membro, planosEmEscopo);
        if (contrato is null)
        {
            return null;
        }

        var nome = MontarNome(membro);
        if (nome.Length == 0)
        {
            return null;
        }

        var responsavel = membro.Responsibles?.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.Name));

        return new AlunoEvo
        {
            IdMember = idMember,
            IdMemberMembership = contrato.IdMemberMembership,
            Nome = nome,
            Nascimento = LerData(membro.BirthDate),
            Sexo = ParaSexo(membro.Gender),
            ResponsavelNome = responsavel?.Name?.Trim(),
            Telefone = PrimeiroTelefone(membro),
            Email = PrimeiroEmail(membro),
            Ativo = ContratoVigente(contrato),
            InicioContrato = LerData(contrato.StartDate),
        };
    }

    /// <summary>
    /// Uma linha de <c>/api/v1/entries</c> (ou o corpo de um webhook com o mesmo
    /// formato) vira uma passagem. <c>null</c> quando não há data legível.
    /// </summary>
    /// <remarks>
    /// <b>A hora não é convertida.</b> Pegamos a data e a hora <i>como estão
    /// escritas</i> no texto, ignorando qualquer sufixo de fuso. Ver o cabeçalho de
    /// <c>EvoDtos.cs</c>.
    /// </remarks>
    public static AcessoEvo? ParaAcesso(EvoEntrada entrada)
    {
        ArgumentNullException.ThrowIfNull(entrada);

        if (LerDataHora(entrada.Date) is not var (data, hora))
        {
            return null;
        }

        var pessoa = entrada.IdMember is { } m ? $"m{m}"
            : entrada.IdProspect is { } p ? $"p{p}"
            : entrada.IdEmployee is { } e ? $"e{e}"
            : "x";

        return new AcessoEvo
        {
            IdMember = entrada.IdMember is > 0 ? entrada.IdMember : null,
            Nome = entrada.NameMember?.Trim(),
            Data = data,
            Hora = hora,
            Sentido = Vazio(entrada.EntryAction) ?? Vazio(entrada.EntryType),
            Tipo = Vazio(entrada.EntryType),
            MotivoBloqueio = Vazio(entrada.BlockReason),
            Coletor = Vazio(entrada.Device),
            EhVisitanteOuFuncionario = entrada.IdMember is null && (entrada.IdProspect is not null || entrada.IdEmployee is not null),
            Chave = string.Create(
                CultureInfo.InvariantCulture,
                $"{pessoa}|{data:yyyy-MM-dd}T{hora:HH:mm:ss}|{entrada.IdTurnstile?.ToString(CultureInfo.InvariantCulture) ?? "-"}"),
        };
    }

    /// <summary>
    /// O contrato do membro que está no escopo. Prefere um vigente: quem tem um
    /// contrato de natação encerrado e outro em dia é lido pelo que está em dia.
    /// </summary>
    private static EvoContratoDoMembro? ContratoEmEscopo(EvoMembro membro, IReadOnlySet<long> planos)
    {
        EvoContratoDoMembro? encontrado = null;

        foreach (var contrato in membro.Memberships ?? [])
        {
            if (contrato.IdMembership is not { } id || !planos.Contains(id))
            {
                continue;
            }

            if (ContratoVigente(contrato))
            {
                return contrato;
            }

            encontrado ??= contrato;
        }

        return encontrado;
    }

    /// <summary>
    /// O contrato de natação decide — não o status geral do membro. Alguém pode
    /// estar em dia na musculação e com a natação cancelada.
    /// </summary>
    private static bool ContratoVigente(EvoContratoDoMembro contrato) =>
        string.IsNullOrWhiteSpace(contrato.CancelDate) &&
        SituacoesAtivas.Contains(Normalizar(contrato.MembershipStatus));

    private static string MontarNome(EvoMembro membro)
    {
        var partes = new[] { membro.FirstName, membro.LastName }
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!.Trim());

        var nome = string.Join(' ', partes);
        return nome.Length > 0 ? nome : (membro.RegisterName?.Trim() ?? string.Empty);
    }

    private static string? PrimeiroTelefone(EvoMembro membro)
    {
        // O responsável primeiro: no público infantil o telefone útil é o do adulto.
        foreach (var r in membro.Responsibles ?? [])
        {
            if ((Vazio(r.Cellphone) ?? Vazio(r.Phone)) is { } fone)
            {
                return fone;
            }
        }

        return (membro.Contacts ?? []).Select(c => Vazio(c.Phone)).FirstOrDefault(f => f is not null);
    }

    private static string? PrimeiroEmail(EvoMembro membro) =>
        (membro.Responsibles ?? []).Select(r => Vazio(r.Email)).FirstOrDefault(e => e is not null)
        ?? Vazio(membro.Email);

    private static string? ParaSexo(string? bruto) => Normalizar(bruto) switch
    {
        "m" or "male" or "masculino" => "M",
        "f" or "female" or "feminino" => "F",
        _ => null,
    };

    /// <summary>Data pura a partir do texto da EVO. Nunca passa por fuso.</summary>
    internal static DateOnly? LerData(string? bruto) => LerDataHora(bruto) is var (data, _) ? data : null;

    /// <summary>
    /// Data e hora de parede a partir do texto, como estão escritas. Aceita
    /// <c>yyyy-MM-ddTHH:mm[:ss[.fff]][Z|±hh:mm]</c> — o sufixo de fuso é ignorado
    /// de propósito — e <c>dd/MM/yyyy[ HH:mm[:ss]]</c>.
    /// </summary>
    internal static (DateOnly Data, TimeOnly Hora)? LerDataHora(string? bruto)
    {
        if (string.IsNullOrWhiteSpace(bruto))
        {
            return null;
        }

        var texto = bruto.Trim();

        var iso = IsoRegex().Match(texto);
        if (iso.Success)
        {
            return Montar(iso.Groups["a"].Value, iso.Groups["m"].Value, iso.Groups["d"].Value,
                iso.Groups["h"].Value, iso.Groups["min"].Value, iso.Groups["s"].Value);
        }

        var br = BrRegex().Match(texto);
        if (br.Success)
        {
            return Montar(br.Groups["a"].Value, br.Groups["m"].Value, br.Groups["d"].Value,
                br.Groups["h"].Value, br.Groups["min"].Value, br.Groups["s"].Value);
        }

        return null;

        static (DateOnly, TimeOnly)? Montar(string a, string m, string d, string h, string min, string s)
        {
            var ci = CultureInfo.InvariantCulture;
            try
            {
                var data = new DateOnly(int.Parse(a, ci), int.Parse(m, ci), int.Parse(d, ci));
                var hora = h.Length == 0
                    ? TimeOnly.MinValue
                    : new TimeOnly(int.Parse(h, ci), int.Parse(min, ci), s.Length == 0 ? 0 : int.Parse(s, ci));
                return (data, hora);
            }
            catch (ArgumentOutOfRangeException)
            {
                return null;
            }
        }
    }

    [GeneratedRegex(@"^(?<a>\d{4})-(?<m>\d{2})-(?<d>\d{2})(?:[T ](?<h>\d{2}):(?<min>\d{2})(?::(?<s>\d{2}))?)?")]
    private static partial Regex IsoRegex();

    [GeneratedRegex(@"^(?<d>\d{2})/(?<m>\d{2})/(?<a>\d{4})(?:\s+(?<h>\d{2}):(?<min>\d{2})(?::(?<s>\d{2}))?)?")]
    private static partial Regex BrRegex();

    private static string? Vazio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Minúsculas, sem acento, sem espaço nas pontas — para comparar texto localizado.</summary>
    internal static string Normalizar(string? bruto)
    {
        if (string.IsNullOrWhiteSpace(bruto))
        {
            return string.Empty;
        }

        var decomposto = bruto.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c);
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
