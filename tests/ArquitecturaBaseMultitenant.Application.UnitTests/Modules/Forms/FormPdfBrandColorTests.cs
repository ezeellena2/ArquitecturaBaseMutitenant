using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>«El de la marca» se resuelve al armar el PDF. Un diseño que ya existía no cambia de color.</summary>
public sealed class FormPdfBrandColorTests
{
    private static readonly FormPdfDesign Design = FormPdfDesignPolicy.Default("Pedido", []);

    [Fact]
    public void Only_a_design_that_asks_for_the_brand_takes_its_color()
    {
        var brand = new OrganizationLetterhead("Aurora") { Color = "#AD5028" };
        var chosen = FormPdfDesignPolicy.Normalize(Design with { UseBrandColor = true, Color = "#255B9C" }).Value;

        Assert.Null(chosen.Color);
        Assert.Equal("#AD5028", FormPdfDesignPolicy.WithBrandColor(chosen, brand).Color);
        // Sin color elegido, o con la organización bloqueada, queda el del sistema.
        Assert.Null(FormPdfDesignPolicy.WithBrandColor(chosen, new OrganizationLetterhead("Aurora")).Color);
        Assert.Null(FormPdfDesignPolicy.WithBrandColor(Design, brand).Color);
        Assert.Equal("#255B9C", FormPdfDesignPolicy.WithBrandColor(Design with { Color = "#255B9C" }, brand).Color);
        Assert.DoesNotContain("useBrandColor", FormPdfDesignPolicy.Write(Design), StringComparison.Ordinal);
        Assert.True(FormPdfDesignPolicy.Normalize(Design with { Color = "#25" }).IsFailure);
    }
}
