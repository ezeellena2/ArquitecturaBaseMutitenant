using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>Ubica la marca guardada en la pantalla de la organización con permiso de consulta.</summary>
internal sealed class OrganizationBrandScreenSource : IAssistantScreenSource
{
    internal const string Key = "business.brand";
    internal const string Path = "/org/marca";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new(Key, Access.Business, Path)
        {
            Permissions = [Permissions.Settings.Read],
            HelpTopics = [Key],
        },
    ];
}
