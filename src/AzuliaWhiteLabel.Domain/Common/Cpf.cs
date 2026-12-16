namespace AzuliaWhiteLabel.Domain.Common;

/// <summary>Brazilian CPF, stored as 11 digits with valid check digits.</summary>
public sealed record Cpf
{
    public static readonly Error Invalid = Error.Validation("Cpf.Invalid");

    private Cpf(string value) => Value = value;

    public string Value { get; }

    /// <summary>Accepts formatted input ("123.456.789-09") and keeps only the digits.</summary>
    public static Result<Cpf> Create(string? raw)
    {
        var digits = new string((raw ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        return IsValid(digits) ? Result.Success(new Cpf(digits)) : Result.Failure<Cpf>(Invalid);
    }

    // Persistence only: the value was validated when it was stored.
    public static Cpf Restore(string value) => new(value);

    public override string ToString() => Value;

    private static bool IsValid(string digits)
    {
        if (digits.Length != 11 || digits.All(c => c == digits[0]))
            return false;

        return CheckDigit(digits, 9) == digits[9] - '0' && CheckDigit(digits, 10) == digits[10] - '0';
    }

    private static int CheckDigit(string digits, int length)
    {
        var sum = 0;
        for (var i = 0; i < length; i++)
            sum += (digits[i] - '0') * (length + 1 - i);

        var rest = sum % 11;
        return rest < 2 ? 0 : 11 - rest;
    }
}
