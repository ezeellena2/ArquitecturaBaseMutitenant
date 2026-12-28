using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Companies;

/// <summary>Declara las pantallas de Empresas de la organización para el ícono del Asistente.</summary>
internal sealed class CompanyScreenSource : IAssistantScreenSource
{
    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("business.companies", Access.Business, "/org/empresas")
        {
            Permissions = [Permissions.Companies.Read],
            HelpTopics = ["business.companies"],
        },
        new("business.companies.detail", Access.Business, "/org/empresas/{id}")
        {
            AnyOfPermissions = [Permissions.Companies.Read, Permissions.Company.Members.Read],
            Record = new("company", CompanyReadSource.Company, 1, "companyId"),
            HelpTopics = ["business.companies", "business.members"],
        },
    ];
}
