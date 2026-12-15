using System.Text.RegularExpressions;
using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Schools;

/// <summary>City, state (UF) and ZIP code (CEP, digits only). Every part is optional.</summary>
public sealed partial record SchoolAddress
{
    private const int MaxCityLength = 120;

    private SchoolAddress(string? city, string? state, string? zipCode)
    {
        City = city;
        State = state;
        ZipCode = zipCode;
    }

    public static readonly SchoolAddress Empty = new(null, null, null);

    public string? City { get; }

    /// <summary>Two uppercase letters, e.g. "SP".</summary>
    public string? State { get; }

    /// <summary>Eight digits, e.g. "01310100".</summary>
    public string? ZipCode { get; }

    public static Result<SchoolAddress> Create(string? city, string? state, string? zipCode)
    {
        var normalizedCity = Blank(city)?.Trim();
        if (normalizedCity is { Length: > MaxCityLength })
            return Result.Failure<SchoolAddress>(SchoolErrors.CityInvalid);

        var normalizedState = Blank(state)?.Trim().ToUpperInvariant();
        if (normalizedState is not null && !StatePattern().IsMatch(normalizedState))
            return Result.Failure<SchoolAddress>(SchoolErrors.StateInvalid);

        var normalizedZip = Blank(zipCode) is { } zip ? new string(zip.Where(char.IsAsciiDigit).ToArray()) : null;
        if (normalizedZip is not null && normalizedZip.Length != 8)
            return Result.Failure<SchoolAddress>(SchoolErrors.ZipCodeInvalid);

        return Result.Success(new SchoolAddress(normalizedCity, normalizedState, normalizedZip));
    }

    // Persistence only: the values were validated when they were stored.
    public static SchoolAddress Restore(string? city, string? state, string? zipCode) => new(city, state, zipCode);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    [GeneratedRegex("^[A-Z]{2}$")]
    private static partial Regex StatePattern();
}
