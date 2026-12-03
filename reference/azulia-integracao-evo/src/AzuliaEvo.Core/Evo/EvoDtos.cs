using System.Text.Json.Serialization;

namespace AzuliaEvo.Core.Evo;

// Espelhos dos ViewModels do swagger da EVO
// (https://evo-integracao-api.w12app.com.br/swagger/v1/swagger.json).
//
// Só os campos que esta integração usa, e TUDO anulável: o swagger não marca
// `required` em quase nada, e assumir presença de campo foi a origem de dois
// defeitos na Pacto (FUNC-33: `codigoCliente` que se chamava `codigo`;
// `reposicao` boolean que era string).
//
// DATAS SÃO TEXTO. O JSON da EVO traz data/hora sem fuso ("2026-09-30T07:45:12")
// e o fuso num campo à parte. Desserializar para DateTime/DateTimeOffset deixa o
// runtime "interpretar" o valor; aqui o texto chega intacto e quem o lê é
// `EvoMapeador`, pegando a hora de parede como veio. `class_schedules.start_time`
// é hora de parede e o Supabase roda em UTC: qualquer conversão desloca a aula em
// 3 horas.

/// <summary>Item de <c>GET /api/v1/activities</c>.</summary>
public sealed record EvoAtividade
{
    [JsonPropertyName("idActivity")]
    public long? IdActivity { get; init; }

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("activityGroup")]
    public string? ActivityGroup { get; init; }

    [JsonPropertyName("idActivityGroup")]
    public long? IdActivityGroup { get; init; }

    [JsonPropertyName("inactive")]
    public bool? Inactive { get; init; }
}

/// <summary>Grupo de atividade embutido no plano.</summary>
public sealed record EvoGrupoAtividade
{
    [JsonPropertyName("idGroupActivity")]
    public long? IdGroupActivity { get; init; }

    [JsonPropertyName("name")]
    public string? Name { get; init; }
}

/// <summary>
/// Item de <c>GET /api/v3/membership</c>: o plano e os grupos de atividade que
/// ele libera. É a ponte entre "a academia marcou Natação" e "quem tem contrato
/// de natação".
/// </summary>
public sealed record EvoPlano
{
    [JsonPropertyName("idMembership")]
    public long? IdMembership { get; init; }

    [JsonPropertyName("nameMembership")]
    public string? NameMembership { get; init; }

    /// <summary>Só vem quando a chamada pede <c>showActivitiesGroups=true</c>.</summary>
    [JsonPropertyName("activitiesGroups")]
    public IReadOnlyList<EvoGrupoAtividade>? ActivitiesGroups { get; init; }
}

/// <summary>Contrato do membro.</summary>
public sealed record EvoContratoDoMembro
{
    [JsonPropertyName("idMembership")]
    public long? IdMembership { get; init; }

    [JsonPropertyName("idMemberMembership")]
    public long? IdMemberMembership { get; init; }

    /// <summary>Texto localizado pela cultura do request. Nunca comparado cru.</summary>
    [JsonPropertyName("membershipStatus")]
    public string? MembershipStatus { get; init; }

    [JsonPropertyName("startDate")]
    public string? StartDate { get; init; }

    [JsonPropertyName("cancelDate")]
    public string? CancelDate { get; init; }
}

/// <summary>Telefone do membro.</summary>
public sealed record EvoContato
{
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("phone")]
    public string? Phone { get; init; }
}

/// <summary>Responsável pelo membro — no público infantil, é quem atende o telefone.</summary>
public sealed record EvoResponsavel
{
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("email")]
    public string? Email { get; init; }

    [JsonPropertyName("cellphone")]
    public string? Cellphone { get; init; }

    [JsonPropertyName("phone")]
    public string? Phone { get; init; }
}

/// <summary>Item de <c>GET /api/v2/members</c>.</summary>
public sealed record EvoMembro
{
    [JsonPropertyName("idMember")]
    public long? IdMember { get; init; }

    [JsonPropertyName("firstName")]
    public string? FirstName { get; init; }

    [JsonPropertyName("lastName")]
    public string? LastName { get; init; }

    [JsonPropertyName("registerName")]
    public string? RegisterName { get; init; }

    [JsonPropertyName("gender")]
    public string? Gender { get; init; }

    [JsonPropertyName("birthDate")]
    public string? BirthDate { get; init; }

    [JsonPropertyName("membershipStatus")]
    public string? MembershipStatus { get; init; }

    [JsonPropertyName("status")]
    public string? Status { get; init; }

    [JsonPropertyName("email")]
    public string? Email { get; init; }

    [JsonPropertyName("contacts")]
    public IReadOnlyList<EvoContato>? Contacts { get; init; }

    [JsonPropertyName("responsibles")]
    public IReadOnlyList<EvoResponsavel>? Responsibles { get; init; }

    /// <summary>Só vem quando a chamada pede <c>showMemberships=true</c>.</summary>
    [JsonPropertyName("memberships")]
    public IReadOnlyList<EvoContratoDoMembro>? Memberships { get; init; }
}

/// <summary>
/// Item de <c>GET /api/v1/entries</c> — uma passagem na catraca.
/// </summary>
/// <remarks>
/// Nenhum texto daqui é interpretado nesta camada. O swagger não enumera
/// <c>entryType</c>, <c>entryAction</c> nem <c>blockReason</c>; quem decide é a
/// allowlist <c>AcessosLiberados</c>, preenchida a partir da fase de escuta.
/// </remarks>
public sealed record EvoEntrada
{
    [JsonPropertyName("date")]
    public string? Date { get; init; }

    [JsonPropertyName("timeZone")]
    public string? TimeZone { get; init; }

    [JsonPropertyName("idMember")]
    public long? IdMember { get; init; }

    [JsonPropertyName("nameMember")]
    public string? NameMember { get; init; }

    [JsonPropertyName("idProspect")]
    public long? IdProspect { get; init; }

    [JsonPropertyName("idEmployee")]
    public long? IdEmployee { get; init; }

    [JsonPropertyName("entryType")]
    public string? EntryType { get; init; }

    [JsonPropertyName("entryAction")]
    public string? EntryAction { get; init; }

    [JsonPropertyName("blockReason")]
    public string? BlockReason { get; init; }

    [JsonPropertyName("device")]
    public string? Device { get; init; }

    [JsonPropertyName("idTurnstile")]
    public long? IdTurnstile { get; init; }

    [JsonPropertyName("idBranch")]
    public long? IdBranch { get; init; }
}

/// <summary>Corpo de <c>POST /api/v1/webhook</c>.</summary>
public sealed record EvoWebhookRequisicao
{
    [JsonPropertyName("idBranch")]
    public long? IdBranch { get; init; }

    [JsonPropertyName("eventType")]
    public required string EventType { get; init; }

    [JsonPropertyName("urlCallback")]
    public required string UrlCallback { get; init; }
}

/// <summary>Item de <c>GET /api/v2/webhook</c>.</summary>
public sealed record EvoWebhookRegistrado
{
    [JsonPropertyName("idWebhook")]
    public long? IdWebhook { get; init; }

    [JsonPropertyName("eventType")]
    public string? EventType { get; init; }

    [JsonPropertyName("urlCallback")]
    public string? UrlCallback { get; init; }
}

/// <summary>Uma unidade (filial) que a credencial enxerga.</summary>
public sealed record EvoUnidade(long Id, string Nome);

/// <summary>Um grupo de atividade, como o picker mostra.</summary>
public sealed record EvoGrupo(long Id, string Nome, int Atividades);

/// <summary>Consumo da API no mês, como a EVO informa.</summary>
public sealed record EvoConsumo(int? Requisicoes, decimal? Custo);
