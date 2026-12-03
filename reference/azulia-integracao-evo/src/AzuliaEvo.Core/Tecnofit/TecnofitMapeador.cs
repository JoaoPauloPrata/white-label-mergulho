using System.Globalization;
using AzuliaEvo.Core.Evo;

namespace AzuliaEvo.Core.Tecnofit;

/// <summary>
/// Traduz os DTOs da Tecnofit para os tipos que a conciliação e a catraca já usam
/// com a EVO (<see cref="AlunoEvo"/>, <see cref="AcessoEvo"/>).
/// </summary>
/// <remarks>
/// <para>
/// Os tipos se chamam "Evo" porque nasceram lá, mas descrevem o aluno e a passagem
/// já normalizados — é isso que deixa o <c>Planejador</c> (função pura, com as
/// regras que custaram incidentes na Pacto) ser o MESMO para os dois sistemas.
/// Na Tecnofit, <c>IdMember</c> é o <c>id</c> do cliente (a pessoa, estável) e
/// <c>IdMemberMembership</c> é o <c>id</c> do contrato do cliente (muda na
/// renovação, só informativo — FUNC-33).
/// </para>
/// <para>
/// Todas as decisões sobre vocabulário são <b>allowlist</b> (armadilha 1 do
/// AGENTS.md). As listas nascem da documentação, que enumera os valores; um valor
/// fora dela nunca vira aluno ativo nem presença.
/// </para>
/// </remarks>
public static class TecnofitMapeador
{
    /// <summary>
    /// Situações de contrato do cliente que contam como matrícula vigente.
    /// </summary>
    /// <remarks>
    /// Das sete que a documentação enumera, ficam de fora <c>blocked</c>,
    /// <c>cancelled</c> e <c>finished</c> — o mesmo recorte da EVO, onde bloqueado não é
    /// ativo. <c>pendingPayment</c> entra: parcela em aberto não encerra o contrato, e
    /// desativar uma criança da turma por boleto atrasado é pior do que mantê-la (a
    /// academia já pode barrá-la na catraca). <c>waitingStart</c> entra: é aluno que já
    /// comprou e começa em breve — a matrícula na Azulia fica com a data de hoje.
    /// Comparação feita depois de <see cref="EvoMapeador.Normalizar"/>.
    /// </remarks>
    internal static readonly HashSet<string> SituacoesVigentes = new(StringComparer.Ordinal)
    {
        "active",
        "onleave",
        "pendingpayment",
        "waitingstart",
    };

    /// <summary>
    /// Situações do CLIENTE (não do contrato) que garantem que não há contrato vigente
    /// nenhum. Servem só para economizar a consulta de contratos de quem certamente
    /// não é aluno ativo. Qualquer outra — inclusive vocabulário novo — consulta.
    /// </summary>
    internal static readonly HashSet<string> ClienteSemContrato = new(StringComparer.Ordinal)
    {
        "cancelled",
        "nocontract",
        "prospect",
        "pass",
    };

    /// <summary>Os planos que liberam as modalidades marcadas como natação.</summary>
    public static HashSet<long> PlanosDasModalidades(IEnumerable<TecnofitPlano> planos, IReadOnlyCollection<long> modalidades)
    {
        ArgumentNullException.ThrowIfNull(planos);
        ArgumentNullException.ThrowIfNull(modalidades);

        var alvo = modalidades.ToHashSet();
        return planos
            .Where(p => p.Id is > 0 && p.Modality?.Id is { } m && alvo.Contains(m))
            .Select(p => p.Id!.Value)
            .ToHashSet();
    }

    /// <summary>O catálogo do picker: cada modalidade com quantos planos a liberam.</summary>
    public static IReadOnlyList<TecnofitModalidadeCatalogo> Catalogo(
        IEnumerable<TecnofitModalidade> modalidades, IEnumerable<TecnofitPlano> planos)
    {
        ArgumentNullException.ThrowIfNull(modalidades);
        ArgumentNullException.ThrowIfNull(planos);

        var planosPorModalidade = planos
            .Where(p => p.Modality?.Id is not null)
            .GroupBy(p => p.Modality!.Id!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        return modalidades
            .Where(m => m.Id is > 0 && !string.IsNullOrWhiteSpace(m.Name))
            .DistinctBy(m => m.Id)
            .Select(m => new TecnofitModalidadeCatalogo(
                m.Id!.Value,
                m.Name!.Trim(),
                string.IsNullOrWhiteSpace(m.Description) ? null : m.Description.Trim(),
                planosPorModalidade.GetValueOrDefault(m.Id!.Value)))
            .OrderBy(m => m.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Se vale gastar uma requisição nos contratos deste cliente.</summary>
    public static bool PodeTerContratoVigente(TecnofitCliente cliente)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        return !ClienteSemContrato.Contains(EvoMapeador.Normalizar(cliente.Status));
    }

    /// <summary>
    /// Um cliente vira aluno da natação — ou <c>null</c>, se não tiver contrato num
    /// plano do escopo ou não puder ser identificado.
    /// </summary>
    public static AlunoEvo? ParaAluno(
        TecnofitCliente cliente,
        IReadOnlyList<TecnofitContratoDoCliente> contratos,
        IReadOnlySet<long> planosEmEscopo)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(contratos);
        ArgumentNullException.ThrowIfNull(planosEmEscopo);

        if (cliente.Id is not { } id || id <= 0 || string.IsNullOrWhiteSpace(cliente.Name))
        {
            return null;
        }

        var contrato = ContratoEmEscopo(contratos, planosEmEscopo);
        if (contrato is null)
        {
            return null;
        }

        return Montar(cliente, contrato.Id, Vigente(contrato), EvoMapeador.LerData(contrato.StartDate));
    }

    /// <summary>
    /// Um cliente que JÁ é aluno da Azulia e cuja situação na Tecnofit garante que
    /// não há contrato vigente (<see cref="ClienteSemContrato"/>): vira aluno inativo
    /// sem gastar a consulta de contratos. Só para quem já está no mapa — de quem
    /// não conhecemos, não sabemos sequer se é da natação.
    /// </summary>
    public static AlunoEvo? ParaAlunoSemContrato(TecnofitCliente cliente)
    {
        ArgumentNullException.ThrowIfNull(cliente);

        if (cliente.Id is not { } id || id <= 0 || string.IsNullOrWhiteSpace(cliente.Name) || PodeTerContratoVigente(cliente))
        {
            return null;
        }

        return Montar(cliente, null, ativo: false, inicio: null);
    }

    private static AlunoEvo Montar(TecnofitCliente c, long? contrato, bool ativo, DateOnly? inicio) => new()
    {
        IdMember = c.Id!.Value,
        IdMemberMembership = contrato,
        Nome = c.Name!.Trim(),
        Nascimento = EvoMapeador.LerData(c.Birthday),
        Sexo = c.Gender?.Trim().ToUpperInvariant() switch
        {
            "M" => "M",
            "F" => "F",
            _ => null,
        },
        // A Tecnofit não tem responsável no cadastro. O telefone vem de /contacts,
        // consultado só na hora de criar o aluno (ver ServicoDeSincronizacaoTecnofit).
        Email = string.IsNullOrWhiteSpace(c.Email) ? null : c.Email.Trim(),
        Ativo = ativo,
        InicioContrato = inicio,
    };

    /// <summary>
    /// O contrato do cliente que está no escopo. Prefere um vigente: quem tem um
    /// contrato de natação encerrado e outro em dia é lido pelo que está em dia.
    /// </summary>
    private static TecnofitContratoDoCliente? ContratoEmEscopo(
        IReadOnlyList<TecnofitContratoDoCliente> contratos, IReadOnlySet<long> planos)
    {
        TecnofitContratoDoCliente? encontrado = null;

        foreach (var contrato in contratos)
        {
            if (contrato.ContractId is not { } plano || !planos.Contains(plano))
            {
                continue;
            }

            if (Vigente(contrato))
            {
                return contrato;
            }

            encontrado ??= contrato;
        }

        return encontrado;
    }

    private static bool Vigente(TecnofitContratoDoCliente contrato) =>
        SituacoesVigentes.Contains(EvoMapeador.Normalizar(contrato.Status));

    /// <summary>
    /// O telefone para o responsável. Os tipos de contato não são enumerados pela
    /// documentação; aceita os nomes que significam telefone e, na falta deles, um
    /// contato que só tenha dígitos suficientes para ser um número com DDD.
    /// </summary>
    public static string? PrimeiroTelefone(IEnumerable<TecnofitContato> contatos)
    {
        ArgumentNullException.ThrowIfNull(contatos);

        var lista = contatos.Where(c => !string.IsNullOrWhiteSpace(c.Contact)).ToList();

        var porTipo = lista.FirstOrDefault(c =>
        {
            var tipo = EvoMapeador.Normalizar(c.Type);
            return tipo.Contains("cel", StringComparison.Ordinal) ||
                   tipo.Contains("fone", StringComparison.Ordinal) ||
                   tipo.Contains("phone", StringComparison.Ordinal) ||
                   tipo.Contains("tel", StringComparison.Ordinal) ||
                   tipo.Contains("whats", StringComparison.Ordinal);
        });
        if (porTipo is not null)
        {
            return porTipo.Contact!.Trim();
        }

        return lista
            .Select(c => c.Contact!.Trim())
            .FirstOrDefault(c => !c.Contains('@', StringComparison.Ordinal) && c.Count(char.IsAsciiDigit) is >= 10 and <= 13);
    }

    /// <summary>
    /// Uma linha de <c>/v1/attendances</c> vira uma passagem. <c>null</c> quando não há
    /// data legível. A hora não é convertida: é lida como está escrita.
    /// </summary>
    public static AcessoEvo? ParaAcesso(TecnofitFrequencia f)
    {
        ArgumentNullException.ThrowIfNull(f);

        if (EvoMapeador.LerDataHora(f.Checkin?.CreatedAt) is not var (data, hora))
        {
            return null;
        }

        var id = f.Customer?.Id is > 0 ? f.Customer.Id : null;
        var tipo = Vazio(f.Checkin?.Type) ?? Vazio(f.Type);

        return new AcessoEvo
        {
            IdMember = id,
            Nome = f.Customer?.Name?.Trim(),
            Data = data,
            Hora = hora,
            Sentido = tipo,
            Tipo = Vazio(f.Checkin?.Origin),
            EhVisitanteOuFuncionario = false,
            Chave = string.Create(
                CultureInfo.InvariantCulture,
                $"c{id?.ToString(CultureInfo.InvariantCulture) ?? "x"}|{data:yyyy-MM-dd}T{hora:HH:mm:ss}|{EvoMapeador.Normalizar(tipo)}"),
        };
    }

    private static string? Vazio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>
/// Decide se uma frequência da Tecnofit conta como chegada à aula.
/// </summary>
/// <remarks>
/// A Tecnofit não manda sentido (entrada/saída) nem motivo de bloqueio: a
/// frequência de catraca é o registro de um acesso que a catraca LIBEROU. Por isso
/// a allowlist aqui é do tipo de check-in — só <c>turnstile</c> vale. Turma e
/// crossfit são check-ins por aplicativo, não chegada à piscina. Termo fora da
/// lista vai ao log com o texto cru, para alguém ler e decidir (armadilha 1).
/// </remarks>
public static class FrequenciasLiberadas
{
    internal static readonly HashSet<string> Catraca = new(StringComparer.Ordinal) { "turnstile" };

    internal static readonly HashSet<string> OutrosCheckins = new(StringComparer.Ordinal) { "class", "crossfit" };

    public static VereditoAcesso Avaliar(AcessoEvo acesso, out string detalhe)
    {
        ArgumentNullException.ThrowIfNull(acesso);

        if (acesso.IdMember is null)
        {
            detalhe = "frequência sem cliente — não é aluno";
            return VereditoAcesso.NaoEhAluno;
        }

        if (acesso.Sentido is not { } bruto)
        {
            detalhe = "frequência sem tipo de check-in";
            return VereditoAcesso.VocabularioDesconhecido;
        }

        var tipo = EvoMapeador.Normalizar(bruto);

        if (Catraca.Contains(tipo))
        {
            detalhe = "acesso pela catraca";
            return VereditoAcesso.Liberado;
        }

        detalhe = OutrosCheckins.Contains(tipo)
            ? $"\"{bruto}\" é check-in por aplicativo, não passagem na catraca"
            : $"\"{bruto}\" não está na lista de check-ins conhecidos";
        return VereditoAcesso.VocabularioDesconhecido;
    }
}
