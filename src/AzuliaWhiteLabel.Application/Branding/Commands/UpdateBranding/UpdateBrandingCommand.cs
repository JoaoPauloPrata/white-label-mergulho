using System.Text.Json;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Tenants;
using AzuliaWhiteLabel.Domain.Branding;
using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Branding.Commands.UpdateBranding;

/// <summary>
/// Saves the whole brand of the request tenant (identity, module labels, vocabulary) from the edit screen.
/// Null or blank values go back to the default.
/// </summary>
/// <param name="Radius">"square", "medium" or "rounded".</param>
/// <param name="ModuleLabels">camelCase module key → label.</param>
/// <param name="Terms">camelCase term key → term.</param>
public sealed record UpdateBrandingCommand(
    string? ProductName,
    string? PrimaryColor,
    string? AccentColor,
    string? Radius,
    string? Font,
    string? SidebarColor,
    string? SidebarForeground,
    IReadOnlyDictionary<string, string?>? ModuleLabels,
    IReadOnlyDictionary<string, TermDto?>? Terms) : ICommand<Result>;

internal sealed class UpdateBrandingHandler(
    ITenantBrandingRepository repository, IBrandingQueries queries, ITenantRepository tenants, ITenantContext tenant,
    TimeProvider clock) : ICommandHandler<UpdateBrandingCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateBrandingCommand command, CancellationToken ct)
    {
        if (await BrandingLock.IsLockedAsync(tenants, tenant, ct))
            return Result.Failure(BrandingErrors.PlatformBrandLocked);

        var primary = OptionalColor(command.PrimaryColor);
        if (primary.IsFailure) return primary;
        var accent = OptionalColor(command.AccentColor);
        if (accent.IsFailure) return accent;
        var sidebar = OptionalColor(command.SidebarColor);
        if (sidebar.IsFailure) return sidebar;
        var sidebarForeground = OptionalColor(command.SidebarForeground);
        if (sidebarForeground.IsFailure) return sidebarForeground;

        if (!TryParseEnum<RadiusPreset>(command.Radius ?? "medium", out var radius))
            return Result.Failure(GeneralErrors.ValidationFailed);

        var labels = new Dictionary<ModuleKey, string?>();
        foreach (var (key, label) in command.ModuleLabels ?? new Dictionary<string, string?>())
        {
            if (!TryParseEnum<ModuleKey>(key, out var module)) return Result.Failure(BrandingErrors.ModuleLabelInvalid);
            labels[module] = label;
        }

        var terms = new Dictionary<TermKey, Term?>();
        foreach (var (key, term) in command.Terms ?? new Dictionary<string, TermDto?>())
        {
            if (!TryParseEnum<TermKey>(key, out var termKey)) return Result.Failure(BrandingErrors.TermInvalid);
            if (term is null) { terms[termKey] = null; continue; }
            if (!TryParseEnum<GrammaticalGender>(term.Gender, out var gender)) return Result.Failure(BrandingErrors.TermInvalid);
            terms[termKey] = new Term(term.Singular, term.Plural, gender);
        }

        var now = clock.GetUtcNow();
        var branding = await repository.GetAsync(ct);

        var result = branding.UpdateIdentity(command.ProductName, primary.Value, accent.Value, radius, command.Font, now);
        if (result.IsFailure) return result;
        result = branding.UpdateSidebar(sidebar.Value, sidebarForeground.Value, now);
        if (result.IsFailure) return result;
        result = branding.SetModuleLabels(labels, now);
        if (result.IsFailure) return result;
        result = branding.SetTerms(terms, now);
        if (result.IsFailure) return result;

        await repository.SaveAsync(branding, ct);
        queries.Invalidate();
        return Result.Success();
    }

    private static Result<HexColor?> OptionalColor(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return Result.Success<HexColor?>(null);
        var color = HexColor.Create(raw);
        return color.IsSuccess ? Result.Success<HexColor?>(color.Value) : Result.Failure<HexColor?>(color.Error);
    }

    internal static bool TryParseEnum<T>(string value, out T parsed) where T : struct, Enum
    {
        foreach (var candidate in Enum.GetValues<T>())
        {
            if (JsonNamingPolicy.CamelCase.ConvertName(candidate.ToString()) == value)
            {
                parsed = candidate;
                return true;
            }
        }

        parsed = default;
        return false;
    }
}
