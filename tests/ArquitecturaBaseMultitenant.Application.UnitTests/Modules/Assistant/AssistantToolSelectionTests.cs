using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>Qué pregunta trae las acciones de entrada. Las demás las encuentra el catálogo, con una llamada más.</summary>
public sealed class AssistantToolSelectionTests
{
    [Theory]
    [InlineData("Invitá a lucia@example.com", true)]
    [InlineData("Sacale el rol «Ventas» a Martín Paz", true)]
    [InlineData("Dá de baja a Martín Paz", true)]
    [InlineData("Reenviásela a Ana", true)]
    [InlineData("Volvé a abrir el documento REM-4", true)]
    [InlineData("Prepará un pedido de soporte", true)]
    [InlineData("Quiero pedir el módulo de formularios", true)]
    [InlineData("Resend the invitation to Ana", true)]
    [InlineData("¿Qué roles tiene Martín Paz?", false)]
    [InlineData("¿Cuántos usuarios hay?", false)]
    [InlineData("Contame un chiste", false)]
    [InlineData("sí", false)]
    public void A_change_verb_brings_the_actions_also_with_its_pronoun(string question, bool expected) =>
        Assert.Equal(expected, AssistantToolSelectionPolicy.AsksForChange(
            IdentifierNormalizer.ToAsciiIdentifier(question, ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries)));
}
