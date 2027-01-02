using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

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
    // Dar, mandar o abrir algo para quien pregunta es leer, y «dale» solo es una confirmación.
    [InlineData("Dame la lista de usuarios", false)]
    [InlineData("Dame los roles de Ana", false)]
    [InlineData("Dame los usuarios de baja", false)]
    [InlineData("Mandame el listado", false)]
    [InlineData("¿Me mandás el listado?", false)]
    [InlineData("Mandá el reporte de ventas", false)]
    [InlineData("Abrime el reporte", false)]
    [InlineData("Abrí el reporte de ventas", false)]
    [InlineData("Sacame un listado de los pedidos", false)]
    [InlineData("dale", false)]
    [InlineData("Dale, mostrame los roles", false)]
    [InlineData("Dale, ¿qué roles tiene Ana?", false)]
    [InlineData("Send me the list", false)]
    [InlineData("Open the report", false)]
    // La misma palabra como sustantivo, o dicha de otra persona.
    [InlineData("¿Quién está de baja?", false)]
    [InlineData("¿Qué carga tiene?", false)]
    [InlineData("¿Cuál es la carga de Ana?", false)]
    [InlineData("¿Quién invita a los usuarios?", false)]
    [InlineData("¿Cuándo se publica el formulario?", false)]
    [InlineData("Which requests are open?", false)]
    [InlineData("What is the last change?", false)]
    [InlineData("Sacale el acceso", true)]
    [InlineData("Dar de baja", true)]
    [InlineData("Dalo de baja", true)]
    [InlineData("Dame de baja a Ana", true)]
    [InlineData("Dale a Martín Paz el rol «Ventas mayoristas»", true)]
    [InlineData("Dale acceso a Ana", true)]
    [InlineData("Dale, invitá a Ana", true)]
    [InlineData("Abrí un pedido", true)]
    [InlineData("Abrime un pedido de soporte", true)]
    [InlineData("Mandale la invitación a Ana", true)]
    [InlineData("Prepará", true)]
    [InlineData("Cargale estos datos a Ana", true)]
    [InlineData("Cargá los datos de Ana", true)]
    [InlineData("Creame un rol", true)]
    [InlineData("Ahora publicá el formulario", true)]
    [InlineData("El acceso de Ana tiene que quedar de baja", true)]
    [InlineData("Can you open a request?", true)]
    [InlineData("I want to change the role", true)]
    // Cada frase se mira sola.
    [InlineData("¿Qué roles hay? Creá un rol.", true)]
    [InlineData("Quiero ver quién está\nInvitá a Ana", true)]
    [InlineData("Dale a ana.paz@example.com acceso", true)]
    [InlineData("Hola. ¿Quién invita a los usuarios?", false)]
    public void A_change_verb_brings_the_actions_also_with_its_pronoun(string question, bool expected) =>
        Assert.Equal(expected, AssistantToolSelectionPolicy.AsksForChange(question));
}
