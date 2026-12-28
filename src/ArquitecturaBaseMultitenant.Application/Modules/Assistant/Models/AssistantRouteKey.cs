using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>
/// Claves de enlaces históricos del asistente serializadas como enteros en <c>LinksJson</c>: cualquier valor nuevo se agrega
/// al final para conservar la compatibilidad entre versiones (ADR 0060).
/// </summary>
public enum AssistantRouteKey
{
    [JsonStringEnumMemberName("business.users")] BusinessUsers,
    [JsonStringEnumMemberName("business.roles")] BusinessRoles,
    [JsonStringEnumMemberName("business.companies")] BusinessCompanies,
    [JsonStringEnumMemberName("business.audit")] BusinessAudit,
    [JsonStringEnumMemberName("business.home")] BusinessHome,
    [JsonStringEnumMemberName("platform.organizations")] PlatformOrganizations,
    [JsonStringEnumMemberName("platform.accounts")] PlatformAccounts,
    [JsonStringEnumMemberName("platform.recoveries")] PlatformRecoveries,
    [JsonStringEnumMemberName("platform.audit")] PlatformAudit,
    [JsonStringEnumMemberName("platform.assistant.usage")] PlatformAssistantUsage,
    [JsonStringEnumMemberName("personal.account")] PersonalAccount,
    [JsonStringEnumMemberName("personal.organizations")] PersonalOrganizations,
    [JsonStringEnumMemberName("business.forms.catalogs")] BusinessFormCatalogs,
    [JsonStringEnumMemberName("business.forms.persondata")] BusinessFormPersonData,
    [JsonStringEnumMemberName("business.forms")] BusinessForms,
    [JsonStringEnumMemberName("business.forms.settings")] BusinessFormSettings,
    [JsonStringEnumMemberName("business.forms.records")] BusinessFormRecords,
    [JsonStringEnumMemberName("business.whatsapp.agent")] BusinessWhatsAppAgent,
    [JsonStringEnumMemberName("business.whatsapp.attention")] BusinessWhatsAppAttention,
    [JsonStringEnumMemberName("business.whatsapp.unanswered")] BusinessWhatsAppUnanswered,
    [JsonStringEnumMemberName("business.forms.missing")] BusinessFormMissing,
    [JsonStringEnumMemberName("business.whatsapp.agents")] BusinessWhatsAppAgents,
    [JsonStringEnumMemberName("business.whatsapp.agentDetails")] BusinessWhatsAppAgentDetails,
    [JsonStringEnumMemberName("business.whatsapp.teams")] BusinessWhatsAppTeams,
    [JsonStringEnumMemberName("business.forms.documents")] BusinessFormDocuments,
}
