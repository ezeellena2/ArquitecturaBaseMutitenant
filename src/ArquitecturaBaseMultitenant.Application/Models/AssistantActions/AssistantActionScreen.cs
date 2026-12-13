namespace ArquitecturaBaseMultitenant.Application.Models.AssistantActions;

/// <summary>
/// Las pantallas del núcleo donde se confirma una acción (lista cerrada, ADR 0068 §2). El módulo que propone traduce cada una
/// a su ruta; una pantalla nueva suma su valor y su traducción.
/// </summary>
public enum AssistantActionScreen
{
    /// <summary>El diálogo «Invitar usuario», sobre el Inicio de la organización.</summary>
    InviteUser,
    /// <summary>La ficha de una persona de la organización, con su confirmación de quitar.</summary>
    UserDetail,
    /// <summary>El editor de roles: un rol nuevo o uno que ya existe.</summary>
    RoleEditor,
    /// <summary>El listado de roles, con su confirmación de dar de baja.</summary>
    Roles,
    /// <summary>El editor de un catálogo a mano, con sus opciones (Formularios).</summary>
    CatalogEditor,
    /// <summary>El diálogo de un dato en «Datos de las personas»: uno nuevo o uno que ya existe (Formularios, E16).</summary>
    PersonDataEditor,
    /// <summary>La pestaña «Datos» de la ficha de una persona de la organización (Formularios, E16).</summary>
    MemberData,
    /// <summary>Los formularios: la lista y el formulario, con sus diálogos de dar de baja y de borrar (Formularios, E17).</summary>
    Forms,
    /// <summary>La configuración de Formularios de la organización (E18).</summary>
    FormSettings,
    /// <summary>El detalle de una respuesta y su confirmación de anulación (E21).</summary>
    FormRecord,
    WhatsAppAgent,
    WhatsAppAttention,
    /// <summary>La confirmación de descartar en Preguntas sin respuesta.</summary>
    WhatsAppUnansweredTopics,
    /// <summary>La confirmación de descartar en Formularios que faltan.</summary>
    MissingForms,
    WhatsAppAgentCreate,
    WhatsAppAgentDetails,
    WhatsAppAgents,
    WhatsAppTeamAssistant,
    /// <summary>La bandeja de documentos recibidos y sus confirmaciones.</summary>
    FormDocuments,
}
