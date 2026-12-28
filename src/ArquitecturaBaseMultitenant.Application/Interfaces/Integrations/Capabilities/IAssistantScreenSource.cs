using System.Resources;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;

/// <summary>
/// Declara las pantallas privadas de un área o módulo donde aparece el ícono del Asistente y los recursos donde viven sus
/// nombres y preguntas sugeridas (<c>Screen.&lt;clave&gt;.Name</c> y <c>Screen.&lt;clave&gt;.Ask.1</c> a <c>.3</c>).
/// </summary>
public interface IAssistantScreenSource
{
    IReadOnlyList<AssistantScreen> Screens { get; }

    ResourceManager Texts { get; }
}
