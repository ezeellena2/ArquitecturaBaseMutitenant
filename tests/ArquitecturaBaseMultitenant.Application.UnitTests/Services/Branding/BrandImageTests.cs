using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Services.Branding;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Branding;

/// <summary>Marca selecciona el tratamiento por destino dentro de un único uso de archivos.</summary>
public sealed class BrandImageTests
{
    [Fact]
    public void Brand_registers_only_the_two_known_variants_with_their_own_limits()
    {
        using var services = new ServiceCollection().AddBranding().BuildServiceProvider(validateScopes: true);
        using var scope = services.CreateScope();
        var uses = scope.ServiceProvider.GetServices<IFileUseContributor>().SelectMany(contributor => contributor.Uses);
        var definition = Assert.Single(uses, item => item.Key == "brand:image");

        Assert.False(definition.CreateImageThumbnail);
        Assert.False(definition.AllowsRetainedReferences);
        Assert.Null(definition.ImageSanitization);
        Assert.Equal(3, definition.Types.Count);
        foreach (var type in new[] { FileMediaTypes.Png, FileMediaTypes.Jpeg, FileMediaTypes.Webp })
            Assert.Equal(1024L * 1024, definition.Types[type]);

        var variants = definition.ImageVariants;
        Assert.NotNull(variants);
        Assert.Equal(2, variants.Count);
        Assert.False(variants.ContainsKey("ICON"));
        var logo = variants["logo"];
        Assert.Equal(800, logo.MaxWidth);
        Assert.Equal(400, logo.MaxHeight);
        Assert.Equal(512L * 1024, logo.MaxOutputBytes);
        Assert.Null(logo.MinSquareSide);
        Assert.False(logo.RequirePng);

        var icon = variants["icon"];
        Assert.Equal(256, icon.MaxWidth);
        Assert.Equal(256, icon.MaxHeight);
        Assert.Equal(64, icon.MinSquareSide);
        Assert.True(icon.RequirePng);
        Assert.All(variants.Values, options =>
        {
            Assert.Equal(4000, options.MaxInputSide);
            Assert.True(options.MeasureLuminance);
        });
    }
}
