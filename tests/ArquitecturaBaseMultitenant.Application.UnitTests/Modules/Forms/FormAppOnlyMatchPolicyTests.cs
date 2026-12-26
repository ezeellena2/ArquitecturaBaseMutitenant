using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormAppOnlyMatchPolicyTests
{
    [Theory]
    [InlineData("Pedido de prueba", "Pedido de prueba")]
    [InlineData("pedido prueba", "Pedido de prueba")]
    [InlineData("Cargar el PEDIDO de la Prúeba", "Pedido de prueba")]
    [InlineData("Inspección", "Inspección")]
    [InlineData("Cargar una inspección", null)]
    [InlineData("Pedido", null)]
    [InlineData("Visita técnica", null)]
    [InlineData("de la", null)]
    public void A_request_names_a_form_by_its_words(string requested, string? expected)
    {
        FormAppOnlyNameRow[] forms = [new(Guid.NewGuid(), "Pedido de prueba"), new(Guid.NewGuid(), "Inspección"), new(Guid.NewGuid(), "Obra de la costa")];

        Assert.Equal(expected, FormAppOnlyMatchPolicy.Find(requested, forms)?.Name);
    }

    [Fact]
    public void Two_forms_with_that_name_leave_the_request_as_missing()
    {
        FormAppOnlyNameRow[] forms = [new(Guid.NewGuid(), "Pedido de prueba"), new(Guid.NewGuid(), "Pedido de prueba urgente")];

        Assert.Null(FormAppOnlyMatchPolicy.Find("Pedido de prueba", forms));
    }
}
