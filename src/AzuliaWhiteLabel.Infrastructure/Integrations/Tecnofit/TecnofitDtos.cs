using System.Text.Json.Serialization;

namespace AzuliaWhiteLabel.Infrastructure.Integrations.Tecnofit;

// DTOs of Tecnofit's external API (https://api-externa-tecnofit.readme.io), OpenAPI 1.1.0. Written from the
// documentation, never checked against a real account: everything is optional and texts come in raw; the meaning of
// a value is decided by the connector, with allowlists. Dates are wall dates, read as written.

/// <summary>Envelope of every listing: <c>{ data: [...], meta: {...} }</c>; <c>meta.pages</c> ends the paging.</summary>
internal sealed record TecnofitPage<T>(List<T>? Data, TecnofitMeta? Meta);

internal sealed record TecnofitMeta(int? Total, int? Page, int? Pages);

internal sealed record TecnofitLogin(string? Token, [property: JsonPropertyName("expiration_at")] string? ExpirationAt);

internal sealed record TecnofitModality(long? Id, [property: JsonConverter(typeof(FlexibleTextConverter))] string? Name);

internal sealed record TecnofitModalityRef(long? Id);

/// <summary><c>/v1/contracts</c>: the PLAN on sale (not a student's contract) and its modality.</summary>
internal sealed record TecnofitPlan(long? Id, bool? IsSaleActive, TecnofitModalityRef? Modality);

internal sealed record TecnofitCompanyRef(long? Id);

/// <summary><c>/v1/customers</c>. Status: active, blocked, cancelled, restricted, onLeave, noContract, prospect, pass.</summary>
internal sealed record TecnofitCustomer(
    long? Id, [property: JsonConverter(typeof(FlexibleTextConverter))] string? Name, string? Birthday, string? Email, string? Gender,
    string? Status, TecnofitCompanyRef? Company);

/// <summary>
/// <c>/v1/customers/{id}/contracts</c>: the STUDENT's contract. <c>id</c> is the contract (changes on renewal),
/// <c>contractId</c> the plan. Status: active, blocked, cancelled, onLeave, pendingPayment, finished, waitingStart.
/// </summary>
internal sealed record TecnofitCustomerContract(long? Id, long? ContractId, string? StartDate, string? Status);

internal sealed record TecnofitContact([property: JsonConverter(typeof(FlexibleTextConverter))] string? Contact, string? Type);
