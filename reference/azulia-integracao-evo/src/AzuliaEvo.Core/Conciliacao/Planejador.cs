using System.Globalization;
using AzuliaEvo.Core.Azulia;
using AzuliaEvo.Core.Evo;

namespace AzuliaEvo.Core.Conciliacao;

public sealed record AlunoACriar(AlunoEvo Aluno, DateOnly DataMatricula);

public sealed record AlunoADesativar(Guid StudentId, string ExternalId, string Nome, string Motivo);

/// <summary>Aluno que já existe no Azulia e ainda não tem linha em <c>evo_student_map</c>.</summary>
public sealed record VinculoACorrigir(long IdMember, Guid StudentId, long? IdMemberMembership);

/// <summary>Aluno da EVO que a rodada não toca, e por quê — o balde "ignoradas" da prévia.</summary>
public sealed record AlunoIgnorado(long IdMember, string Nome, string Motivo, string Detalhe);

/// <summary>Aluno que casou e não muda — o balde "sem mudança" da prévia.</summary>
public sealed record AlunoSemMudanca(long IdMember, Guid StudentId, string Nome);

public static class MotivosDesativacao
{
    /// <summary>O contrato de natação deixou de estar vigente na EVO.</summary>
    public const string Status = "status";

    /// <summary>Sumiu da EVO. Só a varredura completa pode concluir isso.</summary>
    public const string Ausente = "ausente";
}

public sealed record FiltroIdade(bool Ativo, int? IdadeMaxima)
{
    public static readonly FiltroIdade Desligado = new(false, null);
}

/// <summary>O que uma rodada faria. Os quatro baldes da prévia, mais os vínculos.</summary>
public sealed record PlanoSincronizacao
{
    public required IReadOnlyList<AlunoACriar> Criar { get; init; }

    public required IReadOnlyList<AlunoADesativar> Desativar { get; init; }

    public required IReadOnlyList<AlunoSemMudanca> SemMudancaLista { get; init; }

    public required IReadOnlyList<AlunoIgnorado> IgnoradosLista { get; init; }

    public int SemMudanca => SemMudancaLista.Count;

    /// <summary>Quantos ignorados por motivo.</summary>
    public IReadOnlyDictionary<string, int> Ignorados =>
        IgnoradosLista.GroupBy(i => i.Motivo).ToDictionary(g => g.Key, g => g.Count());

    public required IReadOnlyList<VinculoACorrigir> Vinculos { get; init; }

    public required int Listados { get; init; }

    /// <summary>Denominador da Trava B: crianças ativas que esta integração gerencia.</summary>
    public required int AtivosGerenciados { get; init; }

    public int TotalIgnorados => IgnoradosLista.Count;

    /// <summary>
    /// Trava B: desativação acima do limite não se aplica sozinha. Devolve o
    /// motivo (texto para o admin) ou nulo se a rodada pode seguir.
    /// </summary>
    public string? AvaliarTravaB(int limitePct)
    {
        if (AtivosGerenciados == 0 || Desativar.Count == 0)
        {
            return null;
        }

        var pct = Desativar.Count * 100.0 / AtivosGerenciados;
        if (pct <= limitePct)
        {
            return null;
        }

        return string.Create(
            CultureInfo.GetCultureInfo("pt-BR"),
            $"{Desativar.Count} de {AtivosGerenciados} aluno(s) ativos ({pct:0.0}%) seriam desativados nesta rodada — " +
            $"acima do limite de {limitePct}%. Nada foi aplicado; \"Retomar integração\" libera a próxima rodada.");
    }
}

/// <summary>
/// Monta o plano de uma rodada. <b>Função pura</b>: sem rede, sem banco, sem
/// relógio implícito — "hoje" é parâmetro. É o que deixa cada regra testável.
/// </summary>
/// <remarks>
/// Espelha <c>montarPlano</c> de <c>supabase/functions/pacto-reconciliacao</c>
/// regra a regra, com três diferenças deliberadas, todas para o lado mais seguro:
/// <list type="number">
///   <item>
///     Identidade pela pessoa (<c>idMember</c>), via <c>evo_student_map</c> e depois
///     <c>students.external_id</c>. Nunca pelo contrato (FUNC-33).
///   </item>
///   <item>
///     Desativação por AUSÊNCIA só em varredura completa. A incremental só enxerga
///     quem mudou; tratar o resto como "sumiu" desativaria a escola inteira.
///   </item>
///   <item>
///     Só é desativado por ausência quem esta integração gerencia (tem linha em
///     <c>evo_student_map</c>). Um aluno com <c>external_id</c> de outro sistema
///     (uma escola que veio da Pacto, uma planilha) nunca some "por ausência na EVO".
///   </item>
/// </list>
/// </remarks>
public static class Planejador
{
    // Mesmos códigos de `PlanIgnore.motivo` da Pacto (students-bulk.functions.ts),
    // para a prévia da tela usar os mesmos rótulos.
    public const string IgnoradoInativo = "novo_inativo";
    public const string IgnoradoAcimaDaIdade = "idade_acima_do_limite";
    public const string IgnoradoSemNascimento = "idade_indefinida";
    public const string IgnoradoAmbiguo = "identificador_repetido";

    public static PlanoSincronizacao Montar(
        IReadOnlyList<AlunoEvo> daEvo,
        IReadOnlyList<AlunoLocal> locais,
        IReadOnlyDictionary<long, Guid> mapa,
        FiltroIdade filtro,
        DateOnly hoje,
        bool varreduraCompleta,
        string fornecedor = "EVO")
    {
        ArgumentNullException.ThrowIfNull(daEvo);
        ArgumentNullException.ThrowIfNull(locais);
        ArgumentNullException.ThrowIfNull(mapa);
        ArgumentNullException.ThrowIfNull(filtro);

        var porId = locais.ToDictionary(l => l.Id);
        var porExterno = locais
            .GroupBy(l => NormalizarExterno(l.ExternalId))
            .ToDictionary(g => g.Key, g => g.ToList());
        var mapeados = mapa.Values.ToHashSet();
        var gerenciados = new HashSet<Guid>(mapeados);

        var criar = new List<AlunoACriar>();
        var desativar = new List<AlunoADesativar>();
        var vinculos = new List<VinculoACorrigir>();
        var ignorados = new List<AlunoIgnorado>();
        var semMudanca = new List<AlunoSemMudanca>();
        var presentes = new HashSet<Guid>();
        var vistos = new HashSet<long>();

        foreach (var aluno in daEvo)
        {
            // A mesma pessoa pode vir duas vezes (dois contratos de natação, páginas
            // que se sobrepõem). Uma linha por pessoa.
            if (!vistos.Add(aluno.IdMember))
            {
                continue;
            }

            var atual = Casar(aluno.IdMember, mapa, porId, porExterno, out var ambiguo);

            if (ambiguo)
            {
                ignorados.Add(new(aluno.IdMember, aluno.Nome, IgnoradoAmbiguo, "o idMember aparece em mais de um aluno do Azulia"));
                continue;
            }

            if (atual is not null)
            {
                presentes.Add(atual.Id);
                gerenciados.Add(atual.Id);

                // Auto-cura: o aluno existia (planilha, rodada anterior que falhou no
                // meio) mas ainda não estava no mapa — grava o vínculo agora.
                if (!mapa.ContainsKey(aluno.IdMember))
                {
                    vinculos.Add(new VinculoACorrigir(aluno.IdMember, atual.Id, aluno.IdMemberMembership));
                }

                if (atual.Ativo && !aluno.Ativo)
                {
                    desativar.Add(new AlunoADesativar(atual.Id, atual.ExternalId, atual.Nome, MotivosDesativacao.Status));
                }
                else
                {
                    // Inclui o aluno inativo no Azulia que voltou a ficar ativo na EVO:
                    // a Pacto também não reativa sozinha — reativar é decisão humana.
                    semMudanca.Add(new(aluno.IdMember, atual.Id, atual.Nome));
                }

                continue;
            }

            // Matrícula nova. O filtro de idade só existe aqui: nunca desativa quem já
            // está no Azulia por ter passado da idade.
            if (filtro.Ativo)
            {
                var idade = Idade(aluno.Nascimento, hoje);
                if (idade is null)
                {
                    ignorados.Add(new(aluno.IdMember, aluno.Nome, IgnoradoSemNascimento, $"sem data de nascimento na {fornecedor}"));
                    continue;
                }

                if (idade > filtro.IdadeMaxima)
                {
                    ignorados.Add(new(aluno.IdMember, aluno.Nome, IgnoradoAcimaDaIdade, $"{idade} anos (limite {filtro.IdadeMaxima})"));
                    continue;
                }
            }

            if (!aluno.Ativo)
            {
                ignorados.Add(new(aluno.IdMember, aluno.Nome, IgnoradoInativo, $"contrato de natação não vigente na {fornecedor}"));
                continue;
            }

            criar.Add(new AlunoACriar(aluno, aluno.InicioContrato is { } inicio && inicio <= hoje ? inicio : hoje));
        }

        if (varreduraCompleta)
        {
            foreach (var local in locais)
            {
                if (local.Ativo &&
                    local.NivelAdulto == false &&
                    mapeados.Contains(local.Id) &&
                    !presentes.Contains(local.Id))
                {
                    desativar.Add(new AlunoADesativar(local.Id, local.ExternalId, local.Nome, MotivosDesativacao.Ausente));
                }
            }
        }

        // Só crianças: a linha de adultos não foi lançada (FUNC-29) e adulto nunca
        // entra no denominador da Trava B.
        var ativosGerenciados = locais.Count(l => l.Ativo && l.NivelAdulto == false && gerenciados.Contains(l.Id));

        return new PlanoSincronizacao
        {
            Criar = criar,
            Desativar = desativar,
            SemMudancaLista = semMudanca,
            IgnoradosLista = ignorados,
            Vinculos = vinculos,
            Listados = vistos.Count,
            AtivosGerenciados = ativosGerenciados,
        };
    }

    private static AlunoLocal? Casar(
        long idMember,
        IReadOnlyDictionary<long, Guid> mapa,
        Dictionary<Guid, AlunoLocal> porId,
        Dictionary<string, List<AlunoLocal>> porExterno,
        out bool ambiguo)
    {
        ambiguo = false;

        // 1) O mapa é a fonte de verdade.
        if (mapa.TryGetValue(idMember, out var id) && porId.TryGetValue(id, out var mapeado))
        {
            return mapeado;
        }

        // 2) `students.external_id` com o idMember (com ou sem zeros à esquerda).
        if (porExterno.TryGetValue(idMember.ToString(CultureInfo.InvariantCulture), out var candidatos))
        {
            if (candidatos.Count > 1)
            {
                ambiguo = true;
                return null;
            }

            return candidatos[0];
        }

        return null;
    }

    internal static string NormalizarExterno(string externo)
    {
        var t = externo.Trim();
        var semZeros = t.TrimStart('0');
        return semZeros.Length > 0 && semZeros.All(char.IsAsciiDigit) ? semZeros : t;
    }

    internal static int? Idade(DateOnly? nascimento, DateOnly hoje)
    {
        if (nascimento is not { } n || n > hoje)
        {
            return null;
        }

        var idade = hoje.Year - n.Year;
        if (hoje < n.AddYears(idade))
        {
            idade--;
        }

        return idade;
    }
}
