using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Auditing;

/// <summary>Declara la pantalla de Auditoría de la organización para el ícono del Asistente.</summary>
internal sealed class OrganizationAuditScreenSource : IAssistantScreenSource
{
    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("business.audit", Access.Business, "/org/auditoria")
        {
            Permissions = [Permissions.Audit.Read],
            HelpTopics = ["business.audit"],
        },
    ];
}
