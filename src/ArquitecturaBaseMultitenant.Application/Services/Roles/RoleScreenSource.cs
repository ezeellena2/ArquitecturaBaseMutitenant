using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Roles;

/// <summary>Declara las pantallas de Roles y permisos de la organización para el ícono del Asistente.</summary>
internal sealed class RoleScreenSource : IAssistantScreenSource
{
    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("business.roles", Access.Business, "/org/roles")
        {
            Permissions = [Permissions.Roles.Read],
            HelpTopics = ["business.roles"],
        },
        new("business.roles.new", Access.Business, "/org/roles/nuevo")
        {
            Permissions = [Permissions.Roles.Manage],
            HelpTopics = ["business.roles"],
        },
        new("business.roles.detail", Access.Business, "/org/roles/{id}")
        {
            Permissions = [Permissions.Roles.Read],
            Record = new("role", RoleReadSource.Roles, 1, "roleId"),
            HelpTopics = ["business.roles"],
        },
    ];
}
