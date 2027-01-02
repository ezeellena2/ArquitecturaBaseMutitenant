using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>El clasificador ordena por el problema. Cómo contactar a alguien no le aporta nada.</summary>
public sealed class HelpdeskClassificationTextPolicyTests
{
    [Theory]
    [InlineData("Escribime a lucia.perez+app@delta.example.com, gracias", "Escribime a […], gracias")]
    [InlineData("Mi número es +54 9 11 4444-5555.", "Mi número es […].")]
    [InlineData("DNI 30.123.456 y CUIT 20-30123456-7", "DNI […] y CUIT […]")]
    [InlineData("Tarjeta 4111 1111 1111 1111", "Tarjeta […]")]
    [InlineData("Error 500 al abrir la factura 1234 del 2026", "Error 500 al abrir la factura 1234 del 2026")]
    [InlineData("Uso @todos en el panel", "Uso @todos en el panel")]
    public void Hides_contact_and_identity_numbers_and_keeps_the_problem(string text, string expected) =>
        Assert.Equal(expected, HelpdeskClassificationTextPolicy.Minimize(text));
}
