using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Declara todas las pantallas privadas del módulo Formularios en Organización y Plataforma para el ícono del Asistente.</summary>
internal sealed class FormScreenSource : IAssistantScreenSource
{
    private const string ModuleKey = "forms";
    private static readonly AssistantScreenRecord FormWithReadPermission = new("form", FormReadSource.Get, 1, "formId")
    {
        RequiredPermission = Permissions.Forms.Read,
    };
    private static readonly AssistantScreenRecord Document = new("formDocument", FormManagementReadSource.Documents, 1, "documentId");

    public ResourceManager Texts => FormsTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("business.forms", Access.Business, "/org/formularios")
        {
            AnyOfPermissions =
            [
                Permissions.Forms.Read,
                Permissions.Forms.RecordsRead,
                Permissions.Forms.RecordsCreate,
                Permissions.Forms.ApprovalsDecide,
            ],
            Module = ModuleKey,
            HelpTopics = ["forms.folders"],
        },
        new("business.forms.folders", Access.Business, "/org/formularios?folder={id}")
        {
            AnyOfPermissions = FormFolderAccessPolicy.MenuPermissions,
            Module = ModuleKey,
            Record = new("folder", FormFolderReadSource.Menu, 1, "folderId"),
            HelpTopics = ["forms.folders"],
        },
        new("business.forms.new", Access.Business, "/org/formularios/nuevo")
        {
            Permissions = [Permissions.Forms.Manage],
            Module = ModuleKey,
            HelpTopics = ["forms.new"],
        },
        new("business.forms.detail", Access.Business, "/org/formularios/{id}")
        {
            Permissions = [Permissions.Forms.Read],
            Module = ModuleKey,
            Record = new("form", FormReadSource.Get, 1, "formId"),
            HelpTopics = ["forms.detail"],
        },
        new("business.forms.records", Access.Business, "/org/formularios/{id}/respuestas")
        {
            AnyOfPermissions =
            [
                Permissions.Forms.RecordsRead,
                Permissions.Forms.RecordsCreate,
                Permissions.Forms.ApprovalsDecide,
            ],
            Module = ModuleKey,
            Record = new("form", FormRecordReadSource.Columns, 1, "formId"),
            HelpTopics = ["forms.records"],
        },
        new("business.forms.entry", Access.Business, "/org/formularios/{id}/cargar")
        {
            Permissions = [Permissions.Forms.RecordsCreate],
            Module = ModuleKey,
            Record = FormWithReadPermission,
            HelpTopics = ["forms.entry"],
        },
        new("business.forms.records.detail", Access.Business, "/org/formularios/{parentId}/respuestas/{id}/completa")
        {
            AnyOfPermissions = [Permissions.Forms.RecordsRead, Permissions.Forms.RecordsCreate],
            Module = ModuleKey,
            Record = new("formRecord", FormRecordReadSource.Get, 1, "recordId", "formId"),
            HelpTopics = ["forms.response"],
        },
        new("business.forms.dashboard", Access.Business, "/org/formularios/{id}/tablero")
        {
            Permissions = [Permissions.Forms.RecordsRead],
            Module = ModuleKey,
            Record = new("form", FormRecordReadSource.Columns, 1, "formId"),
            HelpTopics = ["forms.dashboard"],
        },
        new("business.forms.rules", Access.Business, "/org/formularios/{id}/reglas")
        {
            Permissions = [Permissions.Forms.RulesManage],
            Module = ModuleKey,
            Record = FormWithReadPermission,
            HelpTopics = ["forms.rules"],
        },
        new("business.forms.suggestions", Access.Business, "/org/formularios/{id}/sugerencias")
        {
            Permissions = [Permissions.Forms.SuggestionsManage],
            Module = ModuleKey,
            Record = FormWithReadPermission,
            HelpTopics = ["forms.suggestions"],
        },
        new("business.forms.pdf", Access.Business, "/org/formularios/{id}/pdf")
        {
            Permissions = [Permissions.Forms.RulesManage],
            Module = ModuleKey,
            Record = FormWithReadPermission,
            HelpTopics = ["forms.pdf"],
        },
        new("business.forms.catalogs", Access.Business, "/org/formularios/catalogos")
        {
            Permissions = [Permissions.Forms.CatalogsRead],
            Module = ModuleKey,
            HelpTopics = ["forms.folders"],
        },
        new("business.forms.catalogs.new", Access.Business, "/org/formularios/catalogos/nuevo")
        {
            Permissions = [Permissions.Forms.CatalogsManage],
            Module = ModuleKey,
            HelpTopics = ["forms.catalogs.new"],
        },
        new("business.forms.catalogs.detail", Access.Business, "/org/formularios/catalogos/{id}")
        {
            Permissions = [Permissions.Forms.CatalogsRead],
            Module = ModuleKey,
            Record = new("formCatalog", FormManagementReadSource.Catalog, 1, "catalogId"),
            HelpTopics = ["forms.catalogs"],
        },
        new("business.forms.library", Access.Business, "/org/formularios/biblioteca")
        {
            Permissions = [Permissions.Forms.Manage],
            Module = ModuleKey,
            HelpTopics = ["forms.library"],
        },
        new("business.forms.library.detail", Access.Business, "/org/formularios/biblioteca/{id}")
        {
            Permissions = [Permissions.Forms.Manage],
            Module = ModuleKey,
            HelpTopics = ["forms.library"],
        },
        new("business.forms.documents", Access.Business, "/org/formularios/documentos")
        {
            Permissions = [Permissions.Forms.RecordsRead],
            Module = ModuleKey,
            HelpTopics = ["forms.documents"],
        },
        new("business.forms.documents.detail", Access.Business, "/org/formularios/documentos?documento={id}")
        {
            Permissions = [Permissions.Forms.RecordsRead],
            Module = ModuleKey,
            Record = Document,
            HelpTopics = ["forms.documents"],
        },
        new("business.forms.documents.build", Access.Business, "/org/formularios/documentos/{id}/armar")
        {
            Permissions = [Permissions.Forms.Manage, Permissions.Forms.RecordsRead],
            Module = ModuleKey,
            AlsoRequires = ["assistant"],
            Record = Document,
            HelpTopics = ["forms.documents"],
        },
        new("business.forms.documents.entry", Access.Business, "/org/formularios/documentos/{id}/cargar")
        {
            Permissions = [Permissions.Forms.RecordsRead],
            Module = ModuleKey,
            Record = Document,
            HelpTopics = ["forms.documents"],
        },
        new("business.forms.missing", Access.Business, "/org/formularios/faltan")
        {
            Permissions = [Permissions.Forms.Manage],
            Module = ModuleKey,
            AlsoRequires = ["assistant"],
            HelpTopics = ["forms.missing"],
        },
        new("business.forms.settings", Access.Business, "/org/formularios/configuracion")
        {
            Permissions = [Permissions.Forms.Read],
            Module = ModuleKey,
            HelpTopics = ["forms.settings"],
        },
        new("business.forms.person-data", Access.Business, "/org/datos-de-las-personas")
        {
            Permissions = [Permissions.Forms.PersonDataManage],
            Module = ModuleKey,
            HelpTopics = ["forms.people"],
        },
        new("platform.forms.templates", Access.Platform, "/plataforma/formularios")
        {
            Permissions = [PlatformPermissions.Forms.ManageTemplates],
            HelpTopics = ["platform.formTemplates"],
        },
        new("platform.forms.templates.categories", Access.Platform, "/plataforma/formularios/categorias")
        {
            Permissions = [PlatformPermissions.Forms.ManageTemplates],
            HelpTopics = ["platform.formTemplates"],
        },
        new("platform.forms.templates.detail", Access.Platform, "/plataforma/formularios/{id}")
        {
            Permissions = [PlatformPermissions.Forms.ManageTemplates],
            HelpTopics = ["platform.formTemplates"],
        },
        new("platform.forms.templates.catalog", Access.Platform, "/plataforma/formularios/{parentId}/catalogos/{id}")
        {
            Permissions = [PlatformPermissions.Forms.ManageTemplates],
            HelpTopics = ["platform.formTemplates"],
        },
        new("platform.forms.templates.pdf", Access.Platform, "/plataforma/formularios/{id}/pdf")
        {
            Permissions = [PlatformPermissions.Forms.ManageTemplates],
            HelpTopics = ["platform.formTemplates"],
        },
        new("platform.forms.settings", Access.Platform, "/plataforma/formularios/configuracion")
        {
            Permissions = [PlatformPermissions.Settings.Manage],
            HelpTopics = ["platform.forms"],
        },
    ];
}
