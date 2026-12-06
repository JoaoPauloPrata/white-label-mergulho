using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AzuliaEvo.Core.Tecnofit;

// Os DTOs da API externa da Tecnofit (https://api-externa-tecnofit.readme.io),
// versão 1.1.0 do OpenAPI, lidos em 2026-11-02. Nenhum deles foi conferido contra
// uma resposta real: a integração foi escrita só pela documentação, sem acesso a
// uma conta. Por isso todos os campos são opcionais e os textos entram crus —
// quem decide o que um valor significa é o mapeador, com allowlist.
//
// Datas e horas chegam como texto ("2025-01-15 08:30:00", "1991-01-01") e são lidas
// como estão escritas: hora de PAREDE da academia, sem fuso. Converter para UTC
// desloca a aula em 3 horas (armadilha 3 do AGENTS.md).

/// <summary>Envelope de toda listagem: <c>{ data: [...], meta: {...} }</c>.</summary>
public sealed record TecnofitPagina<T>
{
    public List<T>? Data { get; init; }

    public TecnofitMeta? Meta { get; init; }
}

/// <summary><c>meta</c> das listagens. <c>pages</c> é o que encerra a paginação.</summary>
public sealed record TecnofitMeta
{
    public int? Total { get; init; }

    public int? Page { get; init; }

    [JsonPropertyName("limit_per_page")]
    public int? LimitPerPage { get; init; }

    public int? Pages { get; init; }

    public int? Count { get; init; }
}

/// <summary>Resposta de <c>POST /v1/auth/login</c>.</summary>
public sealed record TecnofitLogin
{
    public string? Token { get; init; }

    [JsonPropertyName("token_type")]
    public string? TokenType { get; init; }

    [JsonPropertyName("expiration_at")]
    public string? ExpirationAt { get; init; }
}

/// <summary><c>GET /v1/companies</c> — a unidade. Na chave multiempresa vem a rede inteira.</summary>
public sealed record TecnofitEmpresa
{
    public long? Id { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? Name { get; init; }
}

/// <summary><c>GET /v1/modalities</c> — é o que a academia marca como "natação".</summary>
public sealed record TecnofitModalidade
{
    public long? Id { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? Name { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? Description { get; init; }
}

/// <summary><c>GET /v1/contracts</c> — o PLANO à venda (não o contrato de um aluno).</summary>
public sealed record TecnofitPlano
{
    public long? Id { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? Name { get; init; }

    public bool? IsSaleActive { get; init; }

    public TecnofitModalidadeRef? Modality { get; init; }
}

public sealed record TecnofitModalidadeRef
{
    public long? Id { get; init; }

    /// <summary>O OpenAPI declara <c>integer</c> com exemplo <c>"PILATES"</c> — aceita os dois.</summary>
    [JsonConverter(typeof(TextoFlexivel))]
    public string? Name { get; init; }
}

/// <summary><c>GET /v1/customers</c> — aluno ou prospect (campo <c>type</c>).</summary>
public sealed record TecnofitCliente
{
    public long? Id { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? Name { get; init; }

    public string? Birthday { get; init; }

    public string? Email { get; init; }

    public string? Gender { get; init; }

    public string? CreatedAt { get; init; }

    /// <summary>active, blocked, cancelled, restricted, onLeave, noContract, prospect, pass.</summary>
    public string? Status { get; init; }

    /// <summary>customer ou prospect.</summary>
    public string? Type { get; init; }

    public TecnofitEmpresaRef? Company { get; init; }
}

public sealed record TecnofitEmpresaRef
{
    public long? Id { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? Name { get; init; }
}

/// <summary>
/// <c>GET /v1/customers/{id}/contracts</c> — o contrato DO ALUNO. <c>id</c> é o
/// contrato (muda na renovação); <c>contractId</c> é o plano.
/// </summary>
public sealed record TecnofitContratoDoCliente
{
    public long? Id { get; init; }

    public long? ContractId { get; init; }

    public string? StartDate { get; init; }

    public string? DueDate { get; init; }

    /// <summary>active, blocked, cancelled, onLeave, pendingPayment, finished, waitingStart.</summary>
    public string? Status { get; init; }
}

/// <summary><c>GET /v1/customers/{id}/contacts</c>.</summary>
public sealed record TecnofitContato
{
    [JsonConverter(typeof(TextoFlexivel))]
    public string? Contact { get; init; }

    public string? Type { get; init; }
}

/// <summary>
/// Uma linha de <c>GET /v1/attendances?type=turnstile</c>. O OpenAPI descreve três
/// formatos (catraca, turma, crossfit); só o da catraca interessa, e o mapeador
/// recusa o resto pelo <c>checkin.type</c>.
/// </summary>
public sealed record TecnofitFrequencia
{
    public TecnofitPessoaRef? Customer { get; init; }

    public TecnofitCheckin? Checkin { get; init; }

    /// <summary>O formato "turma" traz o tipo aqui, fora de <c>checkin</c>.</summary>
    public string? Type { get; init; }

    public TecnofitEmpresaRef? Company { get; init; }
}

public sealed record TecnofitPessoaRef
{
    public long? Id { get; init; }

    [JsonConverter(typeof(TextoFlexivel))]
    public string? Name { get; init; }
}

public sealed record TecnofitCheckin
{
    public string? Type { get; init; }

    public string? CreatedAt { get; init; }

    public string? Origin { get; init; }
}

/// <summary>Uma modalidade no picker "O que é natação".</summary>
public sealed record TecnofitModalidadeCatalogo(long Id, string Nome, string? Descricao, int Planos);

/// <summary>Uma unidade que a credencial enxerga.</summary>
public sealed record TecnofitUnidade(long Id, string Nome);

/// <summary>
/// Aceita texto ou número onde o OpenAPI promete texto. O exemplo de
/// <c>modality.name</c> é <c>"PILATES"</c> com tipo <c>integer</c>: sem isto, a
/// primeira resposta que seguisse o tipo e não o exemplo derrubaria a varredura.
/// </summary>
public sealed class TextoFlexivel : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => reader.TryGetInt64(out var n)
                ? n.ToString(CultureInfo.InvariantCulture)
                : reader.GetDouble().ToString(CultureInfo.InvariantCulture),
            JsonTokenType.True => "true",
            JsonTokenType.False => "false",
            JsonTokenType.Null => null,
            _ => Pular(ref reader),
        };

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(value);
        }
    }

    private static string? Pular(ref Utf8JsonReader reader)
    {
        reader.Skip();
        return null;
    }
}
