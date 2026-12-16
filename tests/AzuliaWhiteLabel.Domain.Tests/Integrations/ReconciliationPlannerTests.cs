using AzuliaWhiteLabel.Domain.Integrations;

namespace AzuliaWhiteLabel.Domain.Tests.Integrations;

/// <summary>The rules of the Azulia Planejador, each one from a real incident (reference/azulia-integracao-evo AGENTS.md §3).</summary>
public class ReconciliationPlannerTests
{
    private static readonly DateOnly Today = new(2026, 12, 16);
    private static readonly Dictionary<string, Guid> NoLinks = [];

    private static VendorStudent Person(string id, bool active = true, DateOnly? birth = null, DateOnly? start = null)
        => new(id, $"Aluno {id}", birth ?? new DateOnly(2015, 1, 1), active, null, null, null, null, start);

    private static LocalStudent Local(Guid id, string? external, bool active = true) => new(id, external, $"Local {external}", active);

    private static ReconciliationPlan Plan(IReadOnlyList<VendorStudent> vendor, IReadOnlyList<LocalStudent> locals,
        IReadOnlyDictionary<string, Guid>? links = null, int? maxAge = null, bool fullScan = true)
        => ReconciliationPlanner.Plan(vendor, locals, links ?? NoLinks, maxAge, Today, fullScan);

    [Fact]
    public void New_active_person_is_created_from_the_contract_start_but_never_in_the_future()
    {
        var plan = Plan([Person("1", start: new DateOnly(2026, 3, 1)), Person("2", start: new DateOnly(2027, 1, 1))], []);

        Assert.Equal([new DateOnly(2026, 3, 1), Today], plan.Create.Select(c => c.StartDate));
    }

    [Fact]
    public void New_inactive_person_is_ignored_not_created()
    {
        var plan = Plan([Person("1", active: false)], []);

        Assert.Empty(plan.Create);
        Assert.Equal(IgnoreReasons.Inactive, Assert.Single(plan.Ignored).Reason);
    }

    [Fact]
    public void Link_is_the_source_of_truth_even_when_external_id_differs()
    {
        var id = Guid.NewGuid();
        var plan = Plan([Person("7")], [Local(id, "something-else")], new Dictionary<string, Guid> { ["7"] = id });

        Assert.Equal(id, Assert.Single(plan.Unchanged).StudentId);
        Assert.Empty(plan.Links);
    }

    [Fact]
    public void External_id_matches_with_leading_zeros_and_creates_the_missing_link()
    {
        var id = Guid.NewGuid();
        var plan = Plan([Person("00123")], [Local(id, "123")]);

        var link = Assert.Single(plan.Links);
        Assert.Equal(("123", id), (link.ExternalPersonId, link.StudentId));
        Assert.Empty(plan.Create);
    }

    [Fact]
    public void Duplicated_external_id_is_ambiguous_and_never_guessed()
    {
        var plan = Plan([Person("5")], [Local(Guid.NewGuid(), "5"), Local(Guid.NewGuid(), "005")]);

        Assert.Equal(IgnoreReasons.Ambiguous, Assert.Single(plan.Ignored).Reason);
        Assert.Empty(plan.Create);
        Assert.Empty(plan.Links);
    }

    [Fact]
    public void Same_person_twice_counts_once()
    {
        var plan = Plan([Person("9"), Person("09")], []);

        Assert.Single(plan.Create);
        Assert.Equal(1, plan.Listed);
    }

    [Fact]
    public void Contract_ending_deactivates_a_known_active_student()
    {
        var id = Guid.NewGuid();
        var plan = Plan([Person("1", active: false)], [Local(id, "1")], new Dictionary<string, Guid> { ["1"] = id });

        var item = Assert.Single(plan.Deactivate);
        Assert.Equal((id, DeactivationReasons.Status), (item.StudentId, item.Reason));
    }

    [Fact]
    public void Vendor_never_reactivates_an_inactive_student()
    {
        var id = Guid.NewGuid();
        var plan = Plan([Person("1")], [Local(id, "1", active: false)], new Dictionary<string, Guid> { ["1"] = id });

        Assert.Empty(plan.Deactivate);
        Assert.Empty(plan.Create);
        Assert.Single(plan.Unchanged);
    }

    [Fact]
    public void Absence_deactivates_only_on_a_full_scan_and_only_linked_students()
    {
        var linked = Guid.NewGuid();
        var fromSpreadsheet = Guid.NewGuid();
        var locals = new[] { Local(linked, "1"), Local(fromSpreadsheet, null) };
        var links = new Dictionary<string, Guid> { ["1"] = linked };

        Assert.Empty(Plan([], locals, links, fullScan: false).Deactivate);
        var item = Assert.Single(Plan([], locals, links, fullScan: true).Deactivate);
        Assert.Equal((linked, DeactivationReasons.Absent), (item.StudentId, item.Reason));
    }

    [Fact]
    public void Age_filter_skips_new_people_but_never_deactivates_who_is_already_a_student()
    {
        var id = Guid.NewGuid();
        var plan = Plan(
            [Person("1", birth: new DateOnly(2000, 1, 1)), Person("2", birth: null) with { BirthDate = null }, Person("3", birth: new DateOnly(2000, 1, 1))],
            [Local(id, "3")], new Dictionary<string, Guid> { ["3"] = id }, maxAge: 17);

        Assert.Equal([IgnoreReasons.AboveMaxAge, IgnoreReasons.NoBirthDate], plan.Ignored.Select(i => i.Reason));
        Assert.Empty(plan.Deactivate);
        Assert.Single(plan.Unchanged);
    }

    [Theory]
    [InlineData(1, 10, false)]
    [InlineData(2, 10, false)]
    [InlineData(3, 10, true)]
    public void Lock_B_compares_deactivations_with_the_managed_active_students(int leaving, int limitPct, bool exceeds)
    {
        var locals = Enumerable.Range(1, 20).Select(i => Local(Guid.NewGuid(), i.ToString())).ToList();
        var links = locals.ToDictionary(l => l.ExternalId!, l => l.Id);
        var staying = locals.Skip(leaving).Select(l => Person(l.ExternalId!)).ToList();

        var plan = Plan(staying, locals, links);

        Assert.Equal(20, plan.ManagedActive);
        Assert.Equal(leaving, plan.Deactivate.Count);
        Assert.Equal(exceeds, plan.ExceedsDeactivationLimit(limitPct));
    }

    [Fact]
    public void Age_counts_the_birthday_of_this_year()
    {
        Assert.Equal(10, ReconciliationPlanner.Age(new DateOnly(2016, 12, 16), Today));
        Assert.Equal(9, ReconciliationPlanner.Age(new DateOnly(2016, 12, 17), Today));
        Assert.Null(ReconciliationPlanner.Age(new DateOnly(2027, 1, 1), Today));
    }
}

public class SchoolIntegrationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static SchoolIntegration New() => SchoolIntegration.Create(Guid.NewGuid(), Guid.NewGuid(), IntegrationVendor.Evo, Now);

    [Fact]
    public void Reconciliation_needs_a_credential()
    {
        var integration = New();

        Assert.Equal(IntegrationErrors.CredentialMissing, integration.UpdateSettings(true, null, 10, [], Now).Error);
        integration.CredentialSaved(Now);
        Assert.True(integration.UpdateSettings(true, null, 10, [" 12 ", "12", ""], Now).IsSuccess);
        Assert.Equal(["12"], integration.Categories);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(121, 10)]
    [InlineData(10, 0)]
    [InlineData(10, 101)]
    public void Settings_reject_values_out_of_range(int maxAge, int limit)
        => Assert.True(New().UpdateSettings(false, maxAge, limit, [], Now).IsFailure);

    [Fact]
    public void Changing_vendor_clears_credential_and_is_blocked_with_linked_students()
    {
        var integration = New();
        integration.CredentialSaved(Now);

        Assert.Equal(IntegrationErrors.VendorChangeBlocked, integration.ChangeVendor(IntegrationVendor.Tecnofit, true, Now).Error);
        Assert.True(integration.ChangeVendor(IntegrationVendor.Tecnofit, false, Now).IsSuccess);
        Assert.False(integration.HasCredential);
    }

    [Fact]
    public void Resume_after_a_pause_allows_one_run_above_the_limit()
    {
        var integration = New();

        Assert.Equal(IntegrationErrors.NotPaused, integration.Resume(Now).Error);
        integration.Pause("deactivationLimit", Now);
        Assert.True(integration.Resume(Now).IsSuccess);
        Assert.True(integration.OverrideLimitOnce);
        integration.LimitOverrideUsed(Now);
        Assert.False(integration.OverrideLimitOnce);
    }
}
