namespace ArquitecturaBaseMultitenant.ArchitectureTests;

// La parte de Formularios de las acciones declaradas (ADR 0068, E17): publicar no se declara, porque la IA nunca publica, y
// reactivar un formulario dado de baja también es publicar; copiar nace en borrador y sigue con su propuesta (0057). Sale con
// el módulo.
public sealed partial class AssistantActionDeclarationTests
{
    static partial void ContributeFormsNotDeclarable(List<NotDeclarableRoute> routes) => routes.AddRange(
    [
        new("POST", "api/organization/forms/{id}/publications", "publicar un formulario: la IA nunca publica (0057)"),
        new("POST", "api/organization/forms/{id}/copies", "copiar un formulario: nace en borrador (0057)"),
    ]);
}
