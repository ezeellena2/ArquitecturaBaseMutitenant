using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Declara todas las pantallas privadas del módulo WhatsApp en Personal, Organización y Plataforma para el ícono del Asistente.</summary>
internal sealed class WhatsAppScreenSource : IAssistantScreenSource
{
    private const string ModuleKey = "whatsapp";

    public ResourceManager Texts => WhatsAppTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("personal.whatsapp.messages", Access.Consumer, "/mensajes")
        {
            Module = ModuleKey,
            HelpTopics = ["whatsapp.messages"],
        },
        new("personal.whatsapp.messages.detail", Access.Consumer, "/mensajes/{id}")
        {
            Module = ModuleKey,
            HelpTopics = ["whatsapp.messages"],
        },
        new("business.whatsapp.chats", Access.Business, "/org/whatsapp/chats")
        {
            AnyOfPermissions = [Permissions.WhatsApp.Customers, Permissions.WhatsApp.Internal],
            Module = ModuleKey,
            HelpTopics = ["whatsapp.chats"],
        },
        new("business.whatsapp.chats.detail", Access.Business, "/org/whatsapp/chats/{id}")
        {
            AnyOfPermissions = [Permissions.WhatsApp.Customers, Permissions.WhatsApp.Internal],
            Module = ModuleKey,
            HelpTopics = ["whatsapp.chats"],
        },
        new("business.whatsapp.contacts", Access.Business, "/org/whatsapp/contactos")
        {
            Permissions = [Permissions.WhatsApp.Customers],
            Module = ModuleKey,
            HelpTopics = ["whatsapp.contacts"],
        },
        new("business.whatsapp.contacts.detail", Access.Business, "/org/whatsapp/contactos/{id}")
        {
            Permissions = [Permissions.WhatsApp.Customers],
            Module = ModuleKey,
            HelpTopics = ["whatsapp.contacts"],
        },
        new("business.whatsapp.broadcasts", Access.Business, "/org/whatsapp/difusiones")
        {
            Permissions = [Permissions.WhatsApp.Broadcasts],
            Module = ModuleKey,
            HelpTopics = ["whatsapp.broadcasts"],
        },
        new("business.whatsapp.broadcasts.new", Access.Business, "/org/whatsapp/difusiones/nueva")
        {
            Permissions = [Permissions.WhatsApp.Broadcasts],
            Module = ModuleKey,
            HelpTopics = ["whatsapp.broadcasts"],
        },
        new("business.whatsapp.broadcasts.detail", Access.Business, "/org/whatsapp/difusiones/{id}")
        {
            Permissions = [Permissions.WhatsApp.Broadcasts],
            Module = ModuleKey,
            HelpTopics = ["whatsapp.broadcasts"],
        },
        new("business.whatsapp.assistant", Access.Business, "/org/whatsapp/asistente")
        {
            Permissions = [Permissions.WhatsApp.Manage],
            Module = ModuleKey,
            AlsoRequires = ["assistant"],
            HelpTopics = ["whatsapp.assistant"],
        },
        new("business.whatsapp.assistants", Access.Business, "/org/whatsapp/asistentes")
        {
            Permissions = [Permissions.WhatsApp.Manage],
            Module = ModuleKey,
            AlsoRequires = ["assistant"],
            HelpTopics = ["whatsapp.assistant"],
        },
        new("business.whatsapp.assistants.detail", Access.Business, "/org/whatsapp/asistentes/{id}")
        {
            Permissions = [Permissions.WhatsApp.Manage],
            Module = ModuleKey,
            AlsoRequires = ["assistant"],
            Record = new("whatsappAssistant", WhatsAppReadSource.Assistants, 1, "assistantId"),
            HelpTopics = ["whatsapp.assistant"],
        },
        new("business.whatsapp.unanswered", Access.Business, "/org/whatsapp/preguntas")
        {
            Permissions = [Permissions.WhatsApp.Manage],
            Module = ModuleKey,
            AlsoRequires = ["assistant"],
            HelpTopics = ["whatsapp.assistant"],
        },
        new("business.whatsapp.bot", Access.Business, "/org/whatsapp/bot")
        {
            Permissions = [Permissions.WhatsApp.Manage],
            Module = ModuleKey,
            HelpTopics = ["whatsapp.admin"],
        },
        new("business.whatsapp.teams", Access.Business, "/org/whatsapp/equipos")
        {
            Permissions = [Permissions.WhatsApp.Manage],
            Module = ModuleKey,
            HelpTopics = ["whatsapp.admin"],
        },
        new("business.whatsapp.numbers", Access.Business, "/org/whatsapp/numeros")
        {
            Permissions = [Permissions.WhatsApp.Manage],
            Module = ModuleKey,
            HelpTopics = ["whatsapp.admin"],
        },
        new("business.whatsapp.templates", Access.Business, "/org/whatsapp/plantillas")
        {
            Permissions = [Permissions.WhatsApp.Manage],
            Module = ModuleKey,
            HelpTopics = ["whatsapp.admin"],
        },
        new("business.whatsapp.settings", Access.Business, "/org/whatsapp/configuracion")
        {
            AnyOfPermissions = [Permissions.Settings.Read, Permissions.Settings.Manage],
            Module = ModuleKey,
            HelpTopics = ["whatsapp.settings"],
        },
        new("business.whatsapp.load-phones", Access.Business, "/org/usuarios/cargar-telefonos")
        {
            Permissions = [Permissions.Users.Invite],
            Module = ModuleKey,
            HelpTopics = ["whatsapp.phones"],
        },
        new("platform.whatsapp.consultations", Access.Platform, "/plataforma/whatsapp")
        {
            Permissions = [PlatformPermissions.WhatsApp.Attend],
            HelpTopics = ["whatsapp.platform.consultations"],
        },
        new("platform.whatsapp.consultations.detail", Access.Platform, "/plataforma/whatsapp/consultas/{id}")
        {
            Permissions = [PlatformPermissions.WhatsApp.Attend],
            HelpTopics = ["whatsapp.platform.consultations"],
        },
        new("platform.whatsapp.bot", Access.Platform, "/plataforma/whatsapp/bot")
        {
            Permissions = [PlatformPermissions.WhatsApp.Manage],
            HelpTopics = ["whatsapp.platform.admin"],
        },
        new("platform.whatsapp.teams", Access.Platform, "/plataforma/whatsapp/equipos")
        {
            Permissions = [PlatformPermissions.WhatsApp.Manage],
            HelpTopics = ["whatsapp.platform.admin"],
        },
        new("platform.whatsapp.number", Access.Platform, "/plataforma/whatsapp/numero")
        {
            Permissions = [PlatformPermissions.WhatsApp.Manage],
            HelpTopics = ["whatsapp.platform.admin"],
        },
        new("platform.whatsapp.templates", Access.Platform, "/plataforma/whatsapp/plantillas")
        {
            Permissions = [PlatformPermissions.WhatsApp.Manage],
            HelpTopics = ["whatsapp.platform.admin"],
        },
    ];
}
