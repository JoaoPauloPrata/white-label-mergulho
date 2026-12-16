using System.Globalization;

namespace AzuliaWhiteLabel.Domain.Integrations;

/// <summary>
/// A person as the vendor reports it, already reduced by the connector: <see cref="Active"/> means a current contract in
/// one of the school's categories (allowlist of the vendor's vocabulary, never a blocklist).
/// </summary>
/// <param name="ExternalPersonId">Id of the person in the vendor, never of the contract (it changes on renewal).</param>
public sealed record VendorStudent(
    string ExternalPersonId, string Name, DateOnly? BirthDate, bool Active, string? GuardianName, string? Phone,
    string? Email, string? Gender, DateOnly? ContractStart);

/// <summary>A student of the school as the planner needs it.</summary>
public sealed record LocalStudent(Guid Id, string? ExternalId, string Name, bool Active);

public sealed record StudentToCreate(VendorStudent Student, DateOnly StartDate);

public sealed record StudentToDeactivate(Guid StudentId, string Name, string Reason);

/// <summary>An existing student that matched by <c>external_id</c> and has no link yet (self-healing).</summary>
public sealed record LinkToCreate(string ExternalPersonId, Guid StudentId);

public sealed record IgnoredStudent(string ExternalPersonId, string Name, string Reason);

public sealed record UnchangedStudent(string ExternalPersonId, Guid StudentId, string Name);

public static class DeactivationReasons
{
    /// <summary>The contract is no longer current in the vendor.</summary>
    public const string Status = "status";

    /// <summary>Gone from the vendor. Only a full scan can conclude it.</summary>
    public const string Absent = "absent";
}

public static class IgnoreReasons
{
    public const string Inactive = "inactive";
    public const string AboveMaxAge = "aboveMaxAge";
    public const string NoBirthDate = "noBirthDate";
    public const string Ambiguous = "ambiguous";
}

/// <summary>What a run would do: the buckets of the preview.</summary>
public sealed record ReconciliationPlan(
    IReadOnlyList<StudentToCreate> Create,
    IReadOnlyList<StudentToDeactivate> Deactivate,
    IReadOnlyList<LinkToCreate> Links,
    IReadOnlyList<UnchangedStudent> Unchanged,
    IReadOnlyList<IgnoredStudent> Ignored,
    int Listed,
    int ManagedActive)
{
    /// <summary>
    /// Lock B: a run that would deactivate more than <paramref name="limitPct"/> of the active students this integration
    /// manages is not applied by itself. Returns true when it exceeds.
    /// </summary>
    public bool ExceedsDeactivationLimit(int limitPct)
        => ManagedActive > 0 && Deactivate.Count > 0 && Deactivate.Count * 100.0 / ManagedActive > limitPct;

    public double DeactivationPct => ManagedActive == 0 ? 0 : Deactivate.Count * 100.0 / ManagedActive;
}

/// <summary>
/// Plans a reconciliation run (task 121). <b>Pure function</b>: no network, no database, "today" is a parameter. Ported
/// rule by rule from the Azulia integrations (Planejador), where each rule came from a real incident:
/// <list type="bullet">
///   <item>Identity by the person: the link table first, then <c>students.external_id</c>; a duplicated
///   <c>external_id</c> is ambiguous and never guessed.</item>
///   <item>Deactivation by absence only on a full scan, and only of students this integration manages (linked). A
///   student from a spreadsheet or from another system never disappears "because the vendor does not list them".</item>
///   <item>The vendor never reactivates anyone: reactivating is a human decision.</item>
///   <item>The age filter only applies to new students: nobody is deactivated for growing older.</item>
/// </list>
/// The caller guarantees Lock A: <paramref name="fromVendor"/> is the complete list or the run does not happen.
/// </summary>
public static class ReconciliationPlanner
{
    public static ReconciliationPlan Plan(
        IReadOnlyList<VendorStudent> fromVendor,
        IReadOnlyList<LocalStudent> locals,
        IReadOnlyDictionary<string, Guid> links,
        int? maxAge,
        DateOnly today,
        bool fullScan)
    {
        var byId = locals.ToDictionary(l => l.Id);
        var byExternal = locals.Where(l => l.ExternalId is not null)
            .GroupBy(l => NormalizeExternal(l.ExternalId!))
            .ToDictionary(g => g.Key, g => g.ToList());
        var linked = links.Values.ToHashSet();
        var managed = new HashSet<Guid>(linked);

        var create = new List<StudentToCreate>();
        var deactivate = new List<StudentToDeactivate>();
        var newLinks = new List<LinkToCreate>();
        var unchanged = new List<UnchangedStudent>();
        var ignored = new List<IgnoredStudent>();
        var present = new HashSet<Guid>();
        var seen = new HashSet<string>();

        foreach (var person in fromVendor)
        {
            var key = NormalizeExternal(person.ExternalPersonId);

            // The same person can come twice (two contracts, overlapping pages): one row per person.
            if (!seen.Add(key)) continue;

            var current = Match(key, links, byId, byExternal, out var ambiguous);
            if (ambiguous)
            {
                ignored.Add(new(person.ExternalPersonId, person.Name, IgnoreReasons.Ambiguous));
                continue;
            }

            if (current is not null)
            {
                present.Add(current.Id);
                managed.Add(current.Id);
                if (!links.ContainsKey(key)) newLinks.Add(new LinkToCreate(key, current.Id));

                if (current.Active && !person.Active)
                    deactivate.Add(new StudentToDeactivate(current.Id, current.Name, DeactivationReasons.Status));
                else
                    unchanged.Add(new UnchangedStudent(person.ExternalPersonId, current.Id, current.Name));
                continue;
            }

            if (maxAge is { } limit)
            {
                var age = Age(person.BirthDate, today);
                if (age is null) { ignored.Add(new(person.ExternalPersonId, person.Name, IgnoreReasons.NoBirthDate)); continue; }
                if (age > limit) { ignored.Add(new(person.ExternalPersonId, person.Name, IgnoreReasons.AboveMaxAge)); continue; }
            }

            if (!person.Active)
            {
                ignored.Add(new(person.ExternalPersonId, person.Name, IgnoreReasons.Inactive));
                continue;
            }

            create.Add(new StudentToCreate(person with { ExternalPersonId = key },
                person.ContractStart is { } start && start <= today ? start : today));
        }

        if (fullScan)
        {
            foreach (var local in locals)
            {
                if (local.Active && linked.Contains(local.Id) && !present.Contains(local.Id))
                    deactivate.Add(new StudentToDeactivate(local.Id, local.Name, DeactivationReasons.Absent));
            }
        }

        return new ReconciliationPlan(create, deactivate, newLinks, unchanged, ignored, seen.Count,
            locals.Count(l => l.Active && managed.Contains(l.Id)));
    }

    private static LocalStudent? Match(string key, IReadOnlyDictionary<string, Guid> links, Dictionary<Guid, LocalStudent> byId,
        Dictionary<string, List<LocalStudent>> byExternal, out bool ambiguous)
    {
        ambiguous = false;

        // 1) The link is the source of truth.
        if (links.TryGetValue(key, out var id) && byId.TryGetValue(id, out var linkedStudent)) return linkedStudent;

        // 2) students.external_id with the vendor id (with or without leading zeros).
        if (!byExternal.TryGetValue(key, out var candidates)) return null;
        if (candidates.Count > 1)
        {
            ambiguous = true;
            return null;
        }
        return candidates[0];
    }

    /// <summary>Numeric ids without leading zeros ("00123" and "123" are the same person); anything else trimmed.</summary>
    public static string NormalizeExternal(string external)
    {
        var trimmed = external.Trim();
        var noZeros = trimmed.TrimStart('0');
        return noZeros.Length > 0 && noZeros.All(char.IsAsciiDigit) ? noZeros : trimmed;
    }

    public static int? Age(DateOnly? birthDate, DateOnly today)
    {
        if (birthDate is not { } birth || birth > today) return null;
        var age = today.Year - birth.Year;
        if (today < birth.AddYears(age)) age--;
        return age;
    }

    public static string Describe(ReconciliationPlan plan, int limitPct) => string.Create(CultureInfo.InvariantCulture,
        $"{plan.Deactivate.Count} of {plan.ManagedActive} managed students ({plan.DeactivationPct:0.0}%) above the limit of {limitPct}%");
}
