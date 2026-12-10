using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Tenants;

/// <summary>
/// A DNS host name in canonical form (lowercase, no trailing dot, no port), e.g. "escola.exemplo.com.br".
/// Internationalized names must arrive in punycode ("xn--...").
/// </summary>
public sealed record HostName
{
    private const int MaxLength = 253;
    private const int MaxLabelLength = 63;

    private HostName(string value) => Value = value;

    public string Value { get; }

    public static Result<HostName> Create(string? raw)
    {
        var value = raw?.Trim().TrimEnd('.').ToLowerInvariant() ?? string.Empty;

        if (value.Length is 0 or > MaxLength)
            return Result.Failure<HostName>(TenantErrors.HostInvalid);

        var labels = value.Split('.');
        if (labels.Length < 2 || !labels.All(IsValidLabel))
            return Result.Failure<HostName>(TenantErrors.HostInvalid);

        return Result.Success(new HostName(value));
    }

    // Persistence only: the value was validated when it was stored.
    public static HostName Restore(string value) => new(value);

    public override string ToString() => Value;

    private static bool IsValidLabel(string label)
        => label.Length is > 0 and <= MaxLabelLength
           && label[0] != '-'
           && label[^1] != '-'
           && label.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
}
