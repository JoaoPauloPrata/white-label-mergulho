namespace AzuliaWhiteLabel.Domain.Common;

/// <summary>Brazilian phone with area code: 10 (landline) or 11 (mobile) digits, no country code.</summary>
public sealed record PhoneNumber
{
    public static readonly Error Invalid = Error.Validation("Phone.Invalid");

    private PhoneNumber(string value) => Value = value;

    public string Value { get; }

    /// <summary>Accepts formatted input ("(11) 91234-5678") and keeps only the digits.</summary>
    public static Result<PhoneNumber> Create(string? raw)
    {
        var digits = new string((raw ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        if (digits.Length is 12 or 13 && digits.StartsWith("55", StringComparison.Ordinal))
            digits = digits[2..];

        return digits.Length is 10 or 11 && digits[0] != '0'
            ? Result.Success(new PhoneNumber(digits))
            : Result.Failure<PhoneNumber>(Invalid);
    }

    // Persistence only: the value was validated when it was stored.
    public static PhoneNumber Restore(string value) => new(value);

    public override string ToString() => Value;
}
