using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Profiles;

namespace AzuliaWhiteLabel.Domain.Tests.Profiles;

public class ProfileTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("529.982.247-25")]
    [InlineData("52998224725")]
    public void Cpf_accepts_valid_check_digits(string raw)
    {
        Assert.Equal("52998224725", Cpf.Create(raw).Value.Value);
    }

    [Theory]
    [InlineData("529.982.247-24")]
    [InlineData("111.111.111-11")]
    [InlineData("1234")]
    [InlineData(null)]
    public void Cpf_rejects_invalid_numbers(string? raw)
    {
        Assert.Equal(Cpf.Invalid, Cpf.Create(raw).Error);
    }

    [Theory]
    [InlineData("(11) 91234-5678", "11912345678")]
    [InlineData("+55 11 3456-7890", "1134567890")]
    public void Phone_keeps_area_code_and_number(string raw, string expected)
    {
        Assert.Equal(expected, PhoneNumber.Create(raw).Value.Value);
    }

    [Theory]
    [InlineData("1234567")]
    [InlineData("01912345678")]
    public void Phone_rejects_invalid_numbers(string raw)
    {
        Assert.Equal(PhoneNumber.Invalid, PhoneNumber.Create(raw).Error);
    }

    [Fact]
    public void Profile_is_complete_only_with_cpf_phone_and_birth_date()
    {
        var profile = Profile.Create(Guid.NewGuid(), "  Ana   Souza ", Now).Value;
        Assert.Equal("Ana Souza", profile.FullName);
        Assert.False(profile.IsComplete);

        var result = profile.UpdatePersonalData("Ana Souza", Cpf.Create("52998224725").Value,
            PhoneNumber.Create("11912345678").Value, new DateOnly(1990, 5, 1), Now);

        Assert.True(result.IsSuccess);
        Assert.True(profile.IsComplete);
    }

    [Fact]
    public void Birth_date_in_the_future_is_rejected()
    {
        var profile = Profile.Create(Guid.NewGuid(), "Ana", Now).Value;

        var result = profile.UpdatePersonalData("Ana", null, null, new DateOnly(2030, 1, 1), Now);

        Assert.Equal(ProfileErrors.BirthDateInvalid, result.Error);
    }

    [Fact]
    public void Password_change_flag_is_set_and_cleared()
    {
        var profile = Profile.Create(Guid.NewGuid(), "Ana", Now).Value;

        profile.RequirePasswordChange(Now);
        Assert.True(profile.MustChangePassword);
        profile.PasswordChanged(Now);
        Assert.False(profile.MustChangePassword);
    }
}
