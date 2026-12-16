namespace AzuliaWhiteLabel.Infrastructure.Integrations.Evo;

// Mirrors of the EVO swagger view models (https://evo-integracao-api.w12app.com.br/swagger/v1/swagger.json), only the
// fields used here and all nullable: the swagger marks almost nothing as required, and assuming a field was the root of
// two defects in the Pacto integration. Dates are text, read as written by VendorText (wall dates, no zone).

internal sealed record EvoActivity(long? IdActivity, string? Name, string? ActivityGroup, long? IdActivityGroup, bool? Inactive);

internal sealed record EvoActivityGroup(long? IdGroupActivity, string? Name);

/// <summary>A plan and the activity groups it releases (only with <c>showActivitiesGroups=true</c>).</summary>
internal sealed record EvoPlan(long? IdMembership, string? NameMembership, IReadOnlyList<EvoActivityGroup>? ActivitiesGroups);

/// <summary>A contract of a member. <c>MembershipStatus</c> is localized: never compared raw.</summary>
internal sealed record EvoMemberContract(
    long? IdMembership, long? IdMemberMembership, string? MembershipStatus, string? StartDate, string? CancelDate);

internal sealed record EvoContact(string? Description, string? Phone);

internal sealed record EvoGuardian(string? Name, string? Email, string? Cellphone, string? Phone);

internal sealed record EvoMember(
    long? IdMember, string? FirstName, string? LastName, string? RegisterName, string? Gender, string? BirthDate,
    string? Email, IReadOnlyList<EvoContact>? Contacts, IReadOnlyList<EvoGuardian>? Responsibles,
    IReadOnlyList<EvoMemberContract>? Memberships);
