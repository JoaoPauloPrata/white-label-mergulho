using System.Text.Json;
using System.Text.RegularExpressions;

namespace AzuliaWhiteLabel.Domain.Branding;

/// <summary>
/// The terms of one tenant (defaults merged with its overrides) and the renderer of the term markers used by
/// every PT-BR text (UI catalog, API error messages, PDFs). The frontend implements the same grammar
/// (<c>frontend/src/lib/vocabulary.ts</c>):
/// <list type="bullet">
/// <item><c>{term:student}</c> singular, <c>{terms:student}</c> plural (as configured, lowercase by default)</item>
/// <item><c>{Term:student}</c>, <c>{Terms:student}</c> with the first letter uppercase</item>
/// <item><c>{g:student|o|a}</c> the masculine or feminine option, following the gender of the term</item>
/// </list>
/// Keys are the camelCase names of <see cref="TermKey"/>. Unknown markers are kept as they are.
/// </summary>
public sealed partial class Vocabulary
{
    public static readonly Vocabulary Default = new(new Dictionary<TermKey, Term>());

    private readonly IReadOnlyDictionary<string, Term> _byName;

    public Vocabulary(IReadOnlyDictionary<TermKey, Term> overrides)
    {
        _byName = Enum.GetValues<TermKey>().ToDictionary(
            KeyName,
            key => overrides.TryGetValue(key, out var term) ? term : BrandingCatalog.DefaultTerms[key]);
    }

    public Term this[TermKey key] => _byName[KeyName(key)];

    public static string KeyName(TermKey key) => JsonNamingPolicy.CamelCase.ConvertName(key.ToString());

    public string Render(string template) => Marker().Replace(template, match =>
    {
        var kind = match.Groups["kind"].Value;
        if (!_byName.TryGetValue(match.Groups["key"].Value, out var term))
            return match.Value;

        return kind switch
        {
            "term" => term.Singular,
            "terms" => term.Plural,
            "Term" => Capitalize(term.Singular),
            "Terms" => Capitalize(term.Plural),
            "g" => term.Gender == GrammaticalGender.Masculine ? match.Groups["m"].Value : match.Groups["f"].Value,
            _ => match.Value
        };
    });

    private static string Capitalize(string value)
        => value.Length == 0 ? value : char.ToUpper(value[0], System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + value[1..];

    [GeneratedRegex(@"\{(?<kind>[Tt]erms?|g):(?<key>[a-zA-Z]+)(?:\|(?<m>[^|}]*)\|(?<f>[^|}]*))?\}")]
    private static partial Regex Marker();
}
