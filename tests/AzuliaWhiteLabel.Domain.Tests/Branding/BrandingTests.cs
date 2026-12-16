using AzuliaWhiteLabel.Domain.Branding;

namespace AzuliaWhiteLabel.Domain.Tests.Branding;

public class BrandingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    private static TenantBranding NewBranding() => TenantBranding.CreateDefault(Guid.NewGuid(), Now);

    private static HexColor Color(string hex) => HexColor.Create(hex).Value;

    [Theory]
    [InlineData("#1A2B3C", "#1a2b3c")]
    [InlineData(" #ffffff ", "#ffffff")]
    public void Hex_color_is_normalized(string raw, string expected) => Assert.Equal(expected, Color(raw).Value);

    [Theory]
    [InlineData("1a2b3c")]
    [InlineData("#fff")]
    [InlineData("red")]
    [InlineData("#12345g")]
    public void Hex_color_rejects_other_formats(string raw)
        => Assert.Equal(BrandingErrors.ColorInvalid, HexColor.Create(raw).Error);

    [Fact]
    public void Contrast_follows_wcag() => Assert.Equal(21, HexColor.White.ContrastWith(HexColor.Black), 1);

    [Theory]
    [InlineData("#0b3d91", "#ffffff")]
    [InlineData("#ffd43b", "#000000")]
    public void Text_over_a_color_is_white_or_black_by_contrast(string background, string text)
        => Assert.Equal(text, TenantBranding.ReadableTextOn(Color(background))!.Value);

    [Fact]
    public void Saving_a_primary_color_derives_its_text_color_and_bumps_the_version()
    {
        var branding = NewBranding();

        var result = branding.UpdateIdentity("Mergulho Pro", Color("#0b3d91"), null, RadiusPreset.Rounded, null, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("#ffffff", branding.PrimaryForeground!.Value);
        Assert.Equal(2, branding.Version);
    }

    [Fact]
    public void Primary_too_light_on_the_white_background_is_refused()
    {
        var result = NewBranding().UpdateIdentity(null, Color("#ffe066"), null, RadiusPreset.Medium, null, Now);

        Assert.Equal(BrandingErrors.PrimaryContrastTooLow, result.Error);
    }

    [Fact]
    public void Sidebar_text_is_derived_from_the_background_when_not_chosen()
    {
        var branding = NewBranding();

        var result = branding.UpdateSidebar(Color("#0b3d91"), null, Now);

        Assert.True(result.IsSuccess);
        Assert.Null(branding.SidebarForeground);
        Assert.Equal("#ffffff", branding.EffectiveSidebarForeground!.Value);
    }

    [Theory]
    [InlineData("#0b3d91", "#1e3a8a")]
    [InlineData(null, "#eeeeee")]
    public void Sidebar_text_without_contrast_over_the_background_is_refused(string? background, string text)
        => Assert.Equal(BrandingErrors.SidebarContrastTooLow,
            NewBranding().UpdateSidebar(background is null ? null : Color(background), Color(text), Now).Error);

    [Theory]
    [InlineData("<b>Pro</b>")]
    [InlineData("{term:student}")]
    public void Product_name_refuses_markup(string name)
        => Assert.Equal(BrandingErrors.ProductNameInvalid,
            NewBranding().UpdateIdentity(name, null, null, RadiusPreset.Medium, null, Now).Error);

    [Fact]
    public void Font_must_come_from_the_closed_list()
        => Assert.Equal(BrandingErrors.FontNotAllowed,
            NewBranding().UpdateIdentity(null, null, null, RadiusPreset.Medium, "Comic Sans", Now).Error);

    [Fact]
    public void Blank_or_default_labels_go_back_to_the_default()
    {
        var branding = NewBranding();

        branding.SetModuleLabels(new Dictionary<ModuleKey, string?>
        {
            [ModuleKey.Students] = " Tripulantes ",
            [ModuleKey.Schedule] = "  ",
            [ModuleKey.Wall] = "Mural"
        }, Now);

        Assert.Equal(new Dictionary<ModuleKey, string> { [ModuleKey.Students] = "Tripulantes" }, branding.ModuleLabels);
    }

    [Fact]
    public void Term_needs_singular_and_plural()
    {
        var result = NewBranding().SetTerms(new Dictionary<TermKey, Term?>
        {
            [TermKey.ClassGroup] = new("grupo", " ", GrammaticalGender.Masculine)
        }, Now);

        Assert.Equal(BrandingErrors.TermInvalid, result.Error);
    }

    [Fact]
    public void Vocabulary_renders_terms_with_number_case_and_gender()
    {
        var vocabulary = new Vocabulary(new Dictionary<TermKey, Term>
        {
            [TermKey.ClassGroup] = new("grupo", "grupos", GrammaticalGender.Masculine)
        });

        Assert.Equal("Novo grupo", vocabulary.Render("{g:classGroup|Novo|Nova} {term:classGroup}"));
        Assert.Equal("Grupos e alunos", vocabulary.Render("{Terms:classGroup} e {terms:student}"));
        Assert.Equal("Nova turma", Vocabulary.Default.Render("{g:classGroup|Novo|Nova} {term:classGroup}"));
        Assert.Equal("Avaliações", Vocabulary.Default.Render("{Terms:evaluation}"));
        Assert.Equal("{term:unknown}", Vocabulary.Default.Render("{term:unknown}"));
    }
}
