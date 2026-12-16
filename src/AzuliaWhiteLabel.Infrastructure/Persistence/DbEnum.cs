using System.Collections.Frozen;
using System.Text.Json;

namespace AzuliaWhiteLabel.Infrastructure.Persistence;

/// <summary>
/// Domain enums stored as <c>text</c> with a <c>check (x in (...))</c>: the value is the snake_case member
/// name (<c>SchoolKind.Licensed</c> ↔ <c>'licensed'</c>, <c>Role.TenantAdmin</c> ↔ <c>'tenant_admin'</c>).
/// The migration's check list must use the same names.
/// </summary>
internal static class DbEnum
{
    public static string Format<T>(T value) where T : struct, Enum => Names<T>.ToColumn[value];

    public static T Parse<T>(string value) where T : struct, Enum
        => Names<T>.FromColumn.TryGetValue(value, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unknown {typeof(T).Name} value '{value}'.");

    /// <summary>Column value as the camelCase name the API returns ("tenant_admin" → "tenantAdmin").</summary>
    public static string Camel(string column)
        => JsonNamingPolicy.CamelCase.ConvertName(string.Concat(column.Split('_').Select(Capitalize)));

    private static string Capitalize(string part) => part.Length == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..];

    private static class Names<T> where T : struct, Enum
    {
        public static readonly FrozenDictionary<T, string> ToColumn = Enum.GetValues<T>()
            .ToFrozenDictionary(v => v, v => JsonNamingPolicy.SnakeCaseLower.ConvertName(v.ToString()));

        public static readonly FrozenDictionary<string, T> FromColumn = ToColumn
            .ToFrozenDictionary(p => p.Value, p => p.Key, StringComparer.Ordinal);
    }
}
