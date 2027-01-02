namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

internal static class ReturnUrls
{
    public const string UnansweredTopics = "/org/whatsapp/preguntas";

    /// <summary>La conversación del Asistente de la persona en esa organización. El acceso sale de <c>tenant</c>.</summary>
    public const string OrganizationAssistantPath = Application.Models.Auth.ReturnUrls.BusinessHomePath + "/asistente";
    /// <summary>Donde cada persona permite o corta su Asistente por WhatsApp: desde Empresa o, con espacio Personal, desde Mensajes.</summary>
    public const string OrganizationAssistantWhatsAppPath = OrganizationAssistantPath + "/whatsapp";
    public const string PersonalAssistantWhatsAppPath = "/mensajes/asistente";
}
