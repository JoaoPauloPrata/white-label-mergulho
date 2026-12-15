using AzuliaWhiteLabel.Domain.Schools;

namespace AzuliaWhiteLabel.Domain.Tests.Schools;

public class SchoolTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_starts_active_with_trimmed_name()
    {
        var school = School.Create(Guid.NewGuid(), "  Unidade Centro ", SchoolAddress.Empty, SchoolKind.Standard, Now).Value;

        Assert.Equal("Unidade Centro", school.Name);
        Assert.True(school.IsActive);
        Assert.NotEqual(Guid.Empty, school.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Create_requires_name(string name)
    {
        Assert.Equal(SchoolErrors.NameInvalid,
            School.Create(Guid.NewGuid(), name, SchoolAddress.Empty, SchoolKind.Standard, Now).Error);
    }

    [Fact]
    public void Pause_and_resume_toggle_once()
    {
        var school = School.Create(Guid.NewGuid(), "Centro", SchoolAddress.Empty, SchoolKind.Standard, Now).Value;

        Assert.True(school.Pause(Now).IsSuccess);
        Assert.False(school.IsActive);
        Assert.Equal(SchoolErrors.AlreadyPaused, school.Pause(Now).Error);
        Assert.True(school.Resume(Now).IsSuccess);
        Assert.Equal(SchoolErrors.NotPaused, school.Resume(Now).Error);
    }

    [Fact]
    public void Address_normalizes_state_and_zip_code()
    {
        var address = SchoolAddress.Create(" Santos ", "sp", "11010-000").Value;

        Assert.Equal(("Santos", "SP", "11010000"), (address.City, address.State, address.ZipCode));
    }

    [Theory]
    [InlineData(null, "SPA", null, "School.StateInvalid")]
    [InlineData(null, null, "1101", "School.ZipCodeInvalid")]
    public void Address_rejects_invalid_parts(string? city, string? state, string? zip, string code)
    {
        Assert.Equal(code, SchoolAddress.Create(city, state, zip).Error.Code);
    }

    [Fact]
    public void Address_blank_parts_become_null()
    {
        var address = SchoolAddress.Create(" ", "", null).Value;

        Assert.Equal(SchoolAddress.Empty, address);
    }
}
