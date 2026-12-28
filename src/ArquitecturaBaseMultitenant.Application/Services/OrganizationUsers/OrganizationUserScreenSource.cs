using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;

/// <summary>Declara las pantallas de Usuarios de la organización para el ícono del Asistente.</summary>
internal sealed class OrganizationUserScreenSource : IAssistantScreenSource
{
    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("business.users", Access.Business, "/org/usuarios")
        {
            Permissions = [Permissions.Users.Read],
            HelpTopics = ["business.users"],
        },
        new("business.users.detail", Access.Business, "/org/usuarios/{id}")
        {
            Permissions = [Permissions.Users.Read],
            Record = new("user", OrganizationUserReadSource.User, 1, "memberId"),
            HelpTopics = ["business.users"],
        },
    ];
}
