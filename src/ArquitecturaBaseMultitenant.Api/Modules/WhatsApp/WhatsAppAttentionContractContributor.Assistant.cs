using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;

/// <summary>Documenta quién permite el Asistente en su WhatsApp, dónde y qué le puede faltar.</summary>
internal sealed partial class WhatsAppAttentionContractContributor
{
    private const string OwnAssistantPath = "/api/me/whatsapp/assistant";
    private const string LinkAssistantPath = "/api/me/whatsapp/conversations/{id}/assistant";
    private const string MemberAssistantPath = "/api/organization/whatsapp/members/{memberId}/assistant";

    private static void DescribeAssistantConsent(string path, OpenApiOperation operation)
    {
        if (path is OwnAssistantPath)
            Append(operation, "«Tu Asistente por WhatsApp» en Mi cuenta, desde Empresa: un renglón por teléfono verificado. enabled=false oculta la caja. "
                + "requiresPersonal indica que se permite desde Personal › Mensajes, después de vincular el chat. Permitir exige mandar en noticeVersion el aviso vigente que devuelve GET, y lo deja aceptado.");
        else if (path is LinkAssistantPath)
            Append(operation, "El mismo permiso para un chat propio de Mensajes. Permitirlo exige el chat vinculado. Cortarlo no exige nada más que ser su dueño.");
        else if (path is MemberAssistantPath)
            Append(operation, "Los teléfonos desde los que un miembro puede preguntarle a su Asistente. DELETE los corta a todos. Nadie puede permitirlo por otra persona.");
    }

    private static void AddAssistantConsentErrors(string path, HttpMethod method, List<HttpContractError> errors, Action<int, string, string?> add)
    {
        if (path is MemberAssistantPath) errors.Add(HttpContractDocumentation.CoreError(404, MemberErrors.NotFoundCode));
        if (path is not (OwnAssistantPath or LinkAssistantPath) || method != HttpMethod.Put) return;
        if (path is OwnAssistantPath) add(404, WhatsAppErrors.LinkNotFoundCode, null);
        errors.Add(HttpContractDocumentation.CoreError(400, "Validation.Failed"));
        errors.Add(HttpContractDocumentation.CoreError(403, AccessErrors.WrongCode));
        errors.Add(HttpContractDocumentation.CoreError(403, LegalErrors.AcceptanceRequiredCode));
    }
}
