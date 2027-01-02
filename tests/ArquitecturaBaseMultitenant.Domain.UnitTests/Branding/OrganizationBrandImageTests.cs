using ArquitecturaBaseMultitenant.Domain.Branding;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Branding;

/// <summary>Qué imagen queda puesta, cuál como anterior y qué archivo sobra en cada cambio.</summary>
public sealed class OrganizationBrandImageTests
{
    private static BrandImage Image() => new(Guid.CreateVersion7(), 200, 100, BrandImageTone.Neutral);

    [Fact]
    public void The_replaced_image_becomes_previous_and_only_the_oldest_file_is_released()
    {
        var (first, second, third) = (Image(), Image(), Image());
        var logo = OrganizationBrandImage.Create(BrandImageKind.Logo);

        Assert.Null(logo.Replace(first));
        Assert.Null(logo.Replace(second));
        Assert.Equal(first.FileId, logo.Replace(third));
        Assert.Equal((third, second), (logo.Current, logo.Previous));
        Assert.Equal(second.FileId, logo.Remove());
        Assert.Equal((null, third), (logo.Current, logo.Previous));
        // Sin nada puesto, subir otra no pierde la que se había quitado.
        Assert.Null(logo.Replace(first));
        Assert.Equal((first, third), (logo.Current, logo.Previous));
        Assert.True(logo.Restore().IsSuccess);
        Assert.Equal((third, first), (logo.Current, logo.Previous));
        Assert.Equal(first.FileId, logo.ForgetPrevious().Value);
        Assert.Equal(BrandErrors.PreviousImageMissing, logo.Restore().Error);
        Assert.Equal(BrandErrors.PreviousImageMissing, logo.ForgetPrevious().Error);
    }

    [Theory]
    [InlineData(1, BrandImageTone.Light)]
    [InlineData(0.3, BrandImageTone.Neutral)]
    [InlineData(0, BrandImageTone.Dark)]
    public void The_tone_tells_where_the_image_gets_lost(double luminance, BrandImageTone tone) =>
        Assert.Equal(tone, BrandImage.ToneOf(luminance));
}
