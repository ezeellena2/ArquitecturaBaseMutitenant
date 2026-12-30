namespace ArquitecturaBaseMultitenant.Domain.Authorization;

/// <summary>Catálogo de permisos de organización y empresa; las rutas declaran permisos, nunca roles.</summary>
public static class Permissions
{
    public const string ClaimType = "permission";

    public static class Modules
    {
        public const string Read = "modules.read";
        public const string Manage = "modules.manage";
    }

    public static class Assistant
    {
        public const string Use = "assistant.use";
        public const string Configure = "assistant.configure";
    }

    /// <summary>
    /// Formularios, respuestas, catálogos y datos de las personas (E12 a E16): «Diseñar formularios» y «Publicar formularios» incluyen
    /// «Ver formularios», «Exportar respuestas» incluye «Ver respuestas», y «Administrar catálogos» incluye «Ver catálogos» (decisión 260).
    /// «Administrar los datos de las personas» no incluye nada: su área no tiene un «Ver» y lo demás que usa es de otra área.
    /// </summary>
    public static class Forms
    {
        public const string Read = "forms.read";
        public const string Manage = "forms.manage";
        public const string Publish = "forms.publish";
        public const string RecordsCreate = "formrecords.create";
        public const string RecordsRead = "formrecords.read";
        public const string RecordsExport = "formrecords.export";
        public const string RecordsCorrect = "formrecords.correct";
        public const string CatalogsRead = "formcatalogs.read";
        public const string CatalogsManage = "formcatalogs.manage";
        public const string PersonDataManage = "formpersondata.manage";
        public const string RulesManage = "formrules.manage";
        public const string SuggestionsManage = "formsuggestions.manage";
        public const string ApprovalsDecide = "formapprovals.decide";
    }

    public static class WhatsApp
    {
        public const string Customers = "whatsapp.customers";
        public const string Internal = "whatsapp.internal";
        public const string Broadcasts = "whatsapp.broadcasts";
        public const string Manage = "whatsapp.manage";
    }

    public static class Users
    {
        public const string Read = "users.read";
        public const string Invite = "users.invite";
        public const string Manage = "users.manage";
    }

    public static class Roles
    {
        public const string Read = "roles.read";
        public const string Manage = "roles.manage";
        public const string Assign = "roles.assign";
    }

    public static class Companies
    {
        public const string Read = "companies.read";
        public const string Manage = "companies.manage";
    }

    public static class Settings
    {
        public const string Read = "settings.read";
        public const string Manage = "settings.manage";
    }

    public static class Audit
    {
        public const string Read = "audit.read";
    }

    public static class PublicPage
    {
        public const string Manage = "publicpage.manage";
    }

    public static class Integrations
    {
        public const string Manage = "integrations.manage";
    }

    public static class Helpdesk
    {
        public const string Request = "helpdesk.request";
        public const string ReadAll = "helpdesk.readall";
        public const string Delete = "helpdesk.delete";
    }

    public static class Company
    {
        public static class Members
        {
            public const string Read = "company.members.read";
            public const string Manage = "company.members.manage";
        }
    }

    public static IReadOnlyCollection<string> OrganizationScoped { get; } =
    [
        Users.Read,
        Users.Invite,
        Users.Manage,
        Roles.Read,
        Roles.Manage,
        Roles.Assign,
        Companies.Read,
        Companies.Manage,
        Settings.Read,
        Settings.Manage,
        Modules.Read,
        Modules.Manage,
        Audit.Read,
        PublicPage.Manage,
        Assistant.Use,
        Assistant.Configure,
        WhatsApp.Customers,
        WhatsApp.Internal,
        WhatsApp.Broadcasts,
        WhatsApp.Manage,
        Forms.Read,
        Forms.Manage,
        Forms.Publish,
        Forms.RecordsCreate,
        Forms.RecordsRead,
        Forms.RecordsExport,
        Forms.RecordsCorrect,
        Forms.CatalogsRead,
        Forms.CatalogsManage,
        Forms.PersonDataManage,
        Forms.RulesManage,
        Forms.SuggestionsManage,
        Forms.ApprovalsDecide,
        Integrations.Manage,
        Helpdesk.Request,
        Helpdesk.ReadAll,
        Helpdesk.Delete,
    ];

    public static IReadOnlyCollection<string> CompanyScoped { get; } =
    [Company.Members.Read, Company.Members.Manage];

    /// <summary>Permisos de organización que una asignación empresarial activa puede aportar.</summary>
    public static IReadOnlyCollection<string> OrganizationProjectedFromCompany { get; } =
    [Assistant.Use];

    public static IReadOnlyCollection<string> All { get; } =
    [.. OrganizationScoped, .. CompanyScoped];

    /// <summary>
    /// Lo que incluye cada permiso que no sirve sin el «Ver» de su misma área (decisión 260): quien lo tiene tiene también
    /// lo incluido, y guardar un rol lo guarda. Nunca de otra área ni del otro catálogo: <see cref="Inclusions"/> lo valida
    /// al componerse. Se invita y se administra desde Usuarios, y se asignan roles eligiéndolos del listado de roles.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyCollection<string>> Includes { get; } =
        new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal)
        {
            [Users.Invite] = [Users.Read],
            [Users.Manage] = [Users.Read],
            [Roles.Manage] = [Roles.Read],
            [Helpdesk.Delete] = [Helpdesk.ReadAll],
            [Roles.Assign] = [Roles.Read],
            [Companies.Manage] = [Companies.Read],
            [Modules.Manage] = [Modules.Read],
            [Settings.Manage] = [Settings.Read],
            [Company.Members.Manage] = [Company.Members.Read],
            [Forms.Manage] = [Forms.Read],
            [Forms.Publish] = [Forms.Read],
            [Forms.RecordsExport] = [Forms.RecordsRead],
            [Forms.RecordsCorrect] = [Forms.RecordsRead],
            [Forms.CatalogsManage] = [Forms.CatalogsRead],
        }.AsReadOnly();

    /// <summary>
    /// Los dos catálogos, el de la organización y el de la empresa, con lo que incluye cada permiso: lo efectivo de unos
    /// permisos es <see cref="PermissionInclusions.Effective"/>.
    /// </summary>
    public static PermissionInclusions Inclusions { get; } =
        PermissionInclusions.Compose([OrganizationScoped, CompanyScoped], Includes);

    /// <summary>
    /// Los permisos de organización efectivos de una persona: lo efectivo de sus roles de organización más lo que se proyecta
    /// desde lo efectivo de cada empresa donde tiene membresía activa (<see cref="OrganizationProjectedFromCompany"/>). Lo usan la
    /// lectura de permisos y los avisos de cambios de acceso (B12 de los arreglos de la revisión), así nunca calculan distinto.
    /// </summary>
    public static IReadOnlyList<string> OrganizationEffective(IEnumerable<string> organization,
        IEnumerable<IEnumerable<string>> companies)
    {
        ArgumentNullException.ThrowIfNull(companies);
        var granted = new SortedSet<string>(Inclusions.Effective(organization), StringComparer.Ordinal);
        foreach (var company in companies)
            granted.UnionWith(Inclusions.Effective(company).Intersect(OrganizationProjectedFromCompany, StringComparer.Ordinal));
        return [.. granted];
    }

    /// <summary>Permisos efectivos por la membresía activa, sin modificar roles ni facultades de integraciones.</summary>
    public static IReadOnlyCollection<string> GrantedByMembership { get; } = [Helpdesk.Request];

    public static IEnumerable<string> EveryActiveMember(IEnumerable<string> organization) =>
        organization.Union(GrantedByMembership, StringComparer.Ordinal);

    /// <summary>Proyecta lo que puede ejercer o delegar una credencial en el alcance de sus roles.</summary>
    public static IReadOnlyList<string> IntegrationEffective(IEnumerable<string> grants) =>
        [.. Inclusions.Effective(grants).Where(permission => permission != Integrations.Manage).Order(StringComparer.Ordinal)];
}
