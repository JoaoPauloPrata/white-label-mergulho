using System.Text.Json.Serialization;
using AzuliaEvo.Core.Tecnofit;

namespace AzuliaEvo.Core.NextFit;

// Os DTOs da API Pública da Next Fit ("Swagger API Pública Next Fit", OpenAPI 3.0.1,
// versão v1), lidos do swagger.json em 2026-12-02. Nenhum deles foi conferido contra
// uma resposta real: a integração foi escrita só pelo swagger, sem acesso a uma
// conta. Por isso todos os campos são opcionais e os textos entram crus — quem
// decide o que um valor significa é o mapeador, com allowlist.
//
// Os enums vêm como TEXTO ("Ativo", "Cancelado") e as datas como `date-time` em
// texto. As datas são lidas como estão escritas (hora de parede, sem fuso):
// converter para UTC desloca o dia (armadilha 3 do AGENTS.md).

/// <summary>Envelope de toda listagem: <c>{ items: [...], temProximaPagina }</c>.</summary>
public sealed record NextFitPagina<T>
{
    public List<T>? Items { get; init; }

    /// <summary>É o que encerra a paginação. Não há total.</summary>
    public bool? TemProximaPagina { get; init; }
}

/// <summary>
/// <c>GET /api/v1/Pessoa/GetClientes</c> — a PESSOA. O <c>id</c> é a identidade estável
/// (vira <c>students.external_id</c>).
/// </summary>
public sealed record NextFitPessoa
{
    public long? Id { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? Nome { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? DataNascimento { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? Sexo { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? Email { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? DddFone { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? Fone { get; init; }

    public bool? Inativo { get; init; }

    /// <summary>
    /// Aponta para outra pessoa. A integração NÃO usa por enquanto (decisão do dono,
    /// 2026-12-02): o aluno entra com o placeholder de responsável.
    /// </summary>
    public long? CodigoClienteResponsavel { get; init; }
}

/// <summary><c>GET /api/v1/ContratoBase</c> — o PLANO (não o contrato de um aluno).</summary>
public sealed record NextFitContratoBase
{
    public long? Id { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? Descricao { get; init; }
}

/// <summary><c>GET /api/v1/ContratoCliente</c> — o contrato de UM aluno num plano.</summary>
public sealed record NextFitContratoCliente
{
    /// <summary>Muda na renovação; só informativo (FUNC-33).</summary>
    public long? Id { get; init; }

    public long? CodigoCliente { get; init; }

    /// <summary>O plano — é por ele que a escola diz o que é natação.</summary>
    public long? CodigoContratoBase { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? DataInicio { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? DataValidade { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? DataEncerramento { get; init; }

    /// <summary><c>Ativo, Cancelado, Encerrado, Suspenso, Bloqueado, Agendado, Erro</c>.</summary>
    [JsonConverter(typeof(TextoFlexivel))]
    public string? Status { get; init; }
}

/// <summary>Um plano no catálogo do picker "O que é natação".</summary>
public sealed record NextFitPlanoCatalogo(long Id, string Descricao, bool Inativo);
