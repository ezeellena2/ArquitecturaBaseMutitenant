using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Branding;

/// <summary>Conserva la elección original y las revisiones anteriores aunque se vuelva a los valores de fábrica.</summary>
public sealed class OrganizationBrandTests
{
    [Fact]
    public void An_update_changes_the_brand_without_changing_a_previous_revision()
    {
        var choices = new BrandColorChoices(MenuAccent: BrandColor.Create("#ffffff").Value);
        var font = BrandFont.Create(BrandFont.PoppinsKey).Value;
        var brand = OrganizationBrand.Create(choices, font);
        var author = Guid.NewGuid();
        var revision = OrganizationBrandRevision.Seal(brand, 1, author, null, DateTime.UnixEpoch);

        Assert.True(brand.Matches(choices, font));
        Assert.False(brand.Matches(choices, BrandFont.Default));
        Assert.False(brand.Matches(BrandColorChoices.Empty, font));
        brand.Update(BrandColorChoices.Empty, BrandFont.Default);

        Assert.True(brand.Matches(BrandColorChoices.Empty, BrandFont.Default));
        Assert.Equal("#FFFFFF", revision.MenuAccent);
        Assert.Equal(BrandFont.PoppinsKey, revision.Font);
        Assert.Equal(author, revision.SavedByUserId);
        Assert.Null(revision.SavedByIntegrationCredentialId);
    }

    [Fact]
    public void Only_a_consecutive_write_by_the_same_integration_can_replace_a_revision()
    {
        var brand = OrganizationBrand.Create(BrandColorChoices.Empty, BrandFont.Default);
        var program = Guid.NewGuid();
        var version = OrganizationBrandRevision.Seal(brand, 1, null, program, DateTime.UnixEpoch);
        Assert.True(version.IsFromSameIntegration(program));
        Assert.False(version.IsFromSameIntegration(null));
        Assert.False(version.IsFromSameIntegration(Guid.NewGuid()));
        var person = OrganizationBrandRevision.Seal(brand, 2, program, null, DateTime.UnixEpoch);
        Assert.False(person.IsFromSameIntegration(null));
        Assert.False(person.IsFromSameIntegration(program));
        Assert.Throws<ArgumentException>(() =>
            OrganizationBrandRevision.Seal(brand, 3, Guid.NewGuid(), program, DateTime.UnixEpoch));
    }
}
