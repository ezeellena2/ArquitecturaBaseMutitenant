using System.Reflection;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
namespace ArquitecturaBaseMultitenant.ArchitectureTests;
/// <summary>Detecta referencias de núcleo hacia un módulo por IL, con un control prohibido.</summary>
public sealed class ModuleIsolationTests
{
    [Fact]
    public void Core_code_does_not_depend_on_optional_modules()
    {
        var assemblies = new[] { "Domain", "Application", "Infrastructure", "Api" }.Select(layer =>
            Assembly.Load("ArquitecturaBaseMultitenant." + layer));
        var violations = assemblies.SelectMany(CallSites.TypeUses).Where(IsForbidden)
            .Select(use => use.Owner + " -> " + use.Type).Distinct();
        Assert.Empty(violations);
    }
    [Fact]
    public void Detector_rejects_module_dependencies_in_the_core()
    {
        string[] prefixes = ["ArquitecturaBaseMultitenant.Domain.WhatsApp.", "ArquitecturaBaseMultitenant.Domain.Assistant.", "ArquitecturaBaseMultitenant.Domain.Forms."];
        bool Classifies(CallSites.TypeUse use) => IsForbidden(use, prefixes);
        Assert.True(Classifies(new("ArquitecturaBaseMultitenant.Application.Services.Identity.UserService",
            "ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services.IWhatsAppWebhookService")));
        Assert.True(Classifies(new("ArquitecturaBaseMultitenant.Infrastructure.Persistence.Reader",
            "ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppContact")));
        Assert.True(Classifies(new("ArquitecturaBaseMultitenant.Domain.Authentication.LoginMethod",
            "ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppContact")));
        Assert.True(Classifies(new("ArquitecturaBaseMultitenant.Application.Services.Profile.ProfileService",
            "ArquitecturaBaseMultitenant.Domain.Assistant.AssistantErrors")));
        Assert.False(Classifies(new("ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services.AssistantConversationService",
            "ArquitecturaBaseMultitenant.Domain.Assistant.AssistantErrors")));
        Assert.True(Classifies(new("ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services.Service",
            "ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Service")));
        Assert.True(Classifies(new("ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services.Service",
            "ArquitecturaBaseMultitenant.Domain.Assistant.AssistantErrors")));
        Assert.True(Classifies(new("ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services.Service",
            "ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppContact")));
        Assert.False(Classifies(new("Program", "ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.WhatsAppApiModule")));
        Assert.False(Classifies(new("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence.ContactRepository",
            "ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppContact")));
        Assert.False(Classifies(new("ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppMessage",
            "ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppContact")));
        // E12: Forms y WhatsApp hablan solo por el puerto neutral del núcleo (C12); ninguno referencia al otro.
        Assert.True(Classifies(new("ArquitecturaBaseMultitenant.Application.Modules.Forms.Services.FormCatalogSourceService",
            "ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence.IWhatsAppContactReader")));
        Assert.True(Classifies(new("ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services.WhatsAppStructuredContactSource",
            "ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs.ContactsCatalogSource")));
        Assert.False(Classifies(new("ArquitecturaBaseMultitenant.Application.Modules.Forms.Services.FormCatalogSourceService",
            "ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredContactSource")));
        Assert.False(Classifies(new("ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services.WhatsAppStructuredContactSource",
            "ArquitecturaBaseMultitenant.Application.Models.StructuredData.StructuredContactQuery")));
        Assert.False(Classifies(new("ArquitecturaBaseMultitenant.Infrastructure.StructuredData.DisabledStructuredContactSource",
            "ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredContactSource")));
        // E14: los cuatro puertos de publicación, envío, captura y lectura de tarjetas mantienen desacoplados a Forms y WhatsApp (§7).
        Assert.True(Classifies(new("ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredFormChannel",
            "ArquitecturaBaseMultitenant.Domain.Forms.FormDefinition")));
        Assert.True(Classifies(new("ArquitecturaBaseMultitenant.Infrastructure.StructuredData.DisabledStructuredFormChannel",
            "ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppErrors")));
        Assert.False(Classifies(new("ArquitecturaBaseMultitenant.Application.Modules.Forms.Services.FormPublicationService",
            "ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredFormChannel")));
        Assert.False(Classifies(new("ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services.WhatsAppFormSendService",
            "ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredFormSource")));
        Assert.False(Classifies(new("ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services.WhatsAppInboundProcessor",
            "ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredRecordSink")));
        Assert.False(Classifies(new("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence.WhatsAppConversationReader",
            "ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredRecordSource")));
        // E16: el fin de una membresía llega a Forms por el aviso neutral del núcleo; el núcleo no nombra sus valores.
        Assert.True(Classifies(new("ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers.OrganizationUserAccessRemover",
            "ArquitecturaBaseMultitenant.Application.Modules.Forms.Services.FormsMembershipEndParticipant")));
        Assert.True(Classifies(new("ArquitecturaBaseMultitenant.Application.Services.Legal.MembershipDeletionParticipant",
            "ArquitecturaBaseMultitenant.Domain.Forms.FormPersonDataValues")));
        Assert.False(Classifies(new("ArquitecturaBaseMultitenant.Application.Modules.Forms.Services.FormsMembershipEndParticipant",
            "ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal.IMembershipEndParticipant")));
        // ADR 0062: a quién conserva la purga de las invitaciones vencidas lo contesta Forms por el puerto del núcleo.
        Assert.True(Classifies(new("ArquitecturaBaseMultitenant.Application.Services.Invitations.ExpiredInvitationRemover",
            "ArquitecturaBaseMultitenant.Application.Modules.Forms.Services.FormsMembershipRetentionParticipant")));
        Assert.False(Classifies(new("ArquitecturaBaseMultitenant.Application.Modules.Forms.Services.FormsMembershipRetentionParticipant",
            "ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal.IMembershipRetentionParticipant")));
    }
    private static readonly string[] OptionalDomainPrefixes = InstalledModules.Names
        .Select(module => "ArquitecturaBaseMultitenant.Domain." + module + ".").ToArray();

    private static bool IsForbidden(CallSites.TypeUse use)
        => IsForbidden(use, OptionalDomainPrefixes);

    private static bool IsForbidden(CallSites.TypeUse use, string[] optionalDomainPrefixes)
    {
        var target = ModuleKey(use.Type, optionalDomainPrefixes);
        return target is not null && use.Owner != "Program"
            && !string.Equals(ModuleKey(use.Owner, optionalDomainPrefixes), target, StringComparison.Ordinal);
    }
    private static string? ModuleKey(string type, string[] optionalDomainPrefixes)
    {
        if (InstalledModules.ModuleOf(type) is { } module) return module;
        var domain = optionalDomainPrefixes.FirstOrDefault(prefix => type.StartsWith(prefix, StringComparison.Ordinal));
        return domain?.Split('.')[2];
    }
}
