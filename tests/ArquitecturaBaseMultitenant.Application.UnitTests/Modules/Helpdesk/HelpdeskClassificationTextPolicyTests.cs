using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>El clasificador ordena por el problema. Cómo contactar a alguien o entrar a su cuenta no le aporta nada.</summary>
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

    [Theory]
    [InlineData("11\u00A04444\u00A05555")]
    [InlineData("11\u20114444\u20115555")]
    [InlineData("11\u20134444\u20135555")]
    [InlineData("11 \u2014 4444 \u2014 5555")]
    [InlineData("11\u22124444\u22125555")]
    [InlineData("+54\u202F11\u20094444\u30005555")]
    [InlineData("11\u200B4444\u200B5555")]
    [InlineData("(011) - 4444-5555")]
    public void Hides_phones_with_any_unicode_dash_or_space(string phone)
    {
        var hidden = HelpdeskClassificationTextPolicy.Minimize($"Llamame al {phone} hoy");
        Assert.DoesNotContain("4444", hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("5555", hidden, StringComparison.Ordinal);
        Assert.EndsWith(" hoy", hidden, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Falla https://app.example.com/pedidos?token=abc#x, ayuda", "Falla […], ayuda")]
    [InlineData("Abrí HTTP://EXAMPLE.COM/a.", "Abrí […].")]
    [InlineData("Entro por www.example.com/inicio y no carga", "Entro por […] y no carga")]
    [InlineData("En app.example.com/r/abc123 queda en blanco", "En […] queda en blanco")]
    [InlineData("En localhost:5173/org?id=7 anda", "En […] anda")]
    [InlineData("postgres://ana:secreta@db.example.com/base", "[…]")]
    [InlineData("La pantalla /org/soporte?pedido=77&token=abc queda en blanco", "La pantalla /org/soporte[…] queda en blanco")]
    public void Hides_web_addresses_with_their_query_and_fragment(string text, string expected) =>
        Assert.Equal(expected, HelpdeskClassificationTextPolicy.Minimize(text));

    [Theory]
    [InlineData("Mi clave es Pepito y no entra", "Mi clave es […] y no entra")]
    [InlineData("La contraseña es: Gato#1 desde ayer", "La contraseña es: […] desde ayer")]
    [InlineData("CONTRASENA=Gato#1", "CONTRASENA=[…]")]
    [InlineData("clave : \"gato negro\" sin efecto", "clave : […] sin efecto")]
    [InlineData("La clave de mi usuario es Gato1 y falla", "La clave de mi usuario es […] y falla")]
    [InlineData("La clave nueva es la Gato1 y falla", "La clave nueva es la […] y falla")]
    [InlineData("El código es 4821 y vence", "El código es […] y vence")]
    [InlineData("El codigo de verificación es 4821", "El codigo de verificación es […]")]
    [InlineData("Me llegó el código 4821 tarde", "Me llegó el código […] tarde")]
    [InlineData("PIN 1234", "PIN […]")]
    [InlineData("token=abc.def-1 vencido", "token=[…] vencido")]
    [InlineData("Authorization: Bearer abc.def", "Authorization: Bearer […]")]
    [InlineData("api key: sk-abc", "api key: […]")]
    [InlineData("My password is hunter and fails", "My password is […] and fails")]
    [InlineData("the code is 9912 today", "the code is […] today")]
    [InlineData("Las claves son Gato y Perro", "Las claves son […] y Perro")]
    [InlineData("clave: nueva.2024", "clave: […]")]
    public void Hides_the_value_written_after_a_credential(string text, string expected) =>
        Assert.Equal(expected, HelpdeskClassificationTextPolicy.Minimize(text));

    [Theory]
    [InlineData("No me llega el código")]
    [InlineData("Quiero cambiar la clave")]
    [InlineData("La clave es incorrecta aunque la escribo bien")]
    [InlineData("La contraseña es muy corta, dice la pantalla")]
    [InlineData("El código es el mismo que ayer")]
    [InlineData("El código no es válido")]
    [InlineData("Cambiar la clave porque el sistema es lento")]
    [InlineData("Da código de error 500 al guardar")]
    [InlineData("El código de producto: A-15 no aparece")]
    [InlineData("El código postal es 5000")]
    [InlineData("Un punto clave es la carga de facturas")]
    [InlineData("My password is wrong")]
    [InlineData("The code is not valid")]
    [InlineData("Opino que pinta bien: seguimos")]
    [InlineData("Adjunto factura.pdf y/o remito.xlsx")]
    [InlineData("Da error en el paso 2/3, ¿qué hago?")]
    [InlineData("Uso la versión 3.5.1 desde las 10:45")]
    public void Keeps_ordinary_text_about_the_problem(string text) =>
        Assert.Equal(text, HelpdeskClassificationTextPolicy.Minimize(text));

    [Fact]
    public void Adversarial_text_is_bounded()
    {
        var started = Stopwatch.GetTimestamp();
        foreach (var unit in new[] { "1 ", "a.", "clave de ", "\"", "a@", "www.", "https://", "?a=", "código de la ", "1\u2014\u2014" })
            Assert.NotNull(HelpdeskClassificationTextPolicy.Minimize(string.Concat(Enumerable.Repeat(unit, 8_000)) + "!"));
        Assert.InRange(Stopwatch.GetElapsedTime(started), TimeSpan.Zero, TimeSpan.FromSeconds(20));
    }
}
