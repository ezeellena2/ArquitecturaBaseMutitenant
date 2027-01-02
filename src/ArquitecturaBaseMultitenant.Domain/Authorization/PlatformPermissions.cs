namespace ArquitecturaBaseMultitenant.Domain.Authorization;

/// <summary>Permisos del backoffice de la plataforma.</summary>
public static class PlatformPermissions
{
    public static class Modules
    {
        public const string Read = "platform.modules.read";
        public const string Manage = "platform.modules.manage";
    }

    public static class Assistant
    {
        public const string Use = "platform.assistant.use";
        public const string Configure = "platform.assistant.configure";
        public const string Read = "platform.assistant.read";
    }

    public static class WhatsApp
    {
        public const string Manage = "platform.whatsapp.manage";
        public const string Attend = "platform.whatsapp.attend";
    }

    public static class Tenants
    {
        public const string Read = "platform.tenants.read";
        public const string Manage = "platform.tenants.manage";
    }

    public static class Accounts
    {
        public const string Read = "platform.accounts.read";
        public const string Manage = "platform.accounts.manage";
    }

    public static class Recoveries
    {
        public const string Manage = "platform.recoveries.manage";
    }

    public static class Legal
    {
        public const string Manage = "platform.legal.manage";
    }

    public static class Operators
    {
        public const string Manage = "platform.operators.manage";
    }

    public static class Jobs
    {
        public const string Read = "platform.jobs.read";
        public const string Manage = "platform.jobs.manage";
        public const string Run = "platform.jobs.run";
        public const string Inspect = "platform.jobs.inspect";
        public const string Review = "platform.jobs.review";
        public const string Recover = "platform.jobs.recover";
    }

    public static class Audit
    {
        public const string Read = "platform.audit.read";
    }

    public static class Settings
    {
        public const string Read = "platform.settings.read";
        public const string Manage = "platform.settings.manage";
    }

    public static class Integrations
    {
        public const string Read = "platform.integrations.read";
        public const string Manage = "platform.integrations.manage";
    }

    public static class Helpdesk
    {
        public const string Read = "platform.helpdesk.read";
        public const string Manage = "platform.helpdesk.manage";
    }

    public static class Forms
    {
        public const string ManageTemplates = "platform.formtemplates.manage";
    }

    /// <summary>
    /// Permisos de gestión: una escritura de Plataforma que exige alguno pide además una prueba reciente del segundo
    /// factor (E9). Atender chats, usar el Asistente y consultar no la piden.
    /// </summary>
    public static IReadOnlyCollection<string> RequiringRecentProof { get; } =
    [Tenants.Manage, Accounts.Manage, Recoveries.Manage, Legal.Manage, Operators.Manage, Settings.Manage,
        Assistant.Configure, WhatsApp.Manage, Integrations.Manage, Forms.ManageTemplates, Modules.Manage, Helpdesk.Manage,
        Jobs.Manage, Jobs.Run, Jobs.Review, Jobs.Recover];

    /// <summary>Permisos iniciales anteriores a módulos opcionales; solo para reparar indicadores de operador legados.</summary>
    public static IReadOnlyCollection<string> LegacyBootstrap { get; } =
    [Tenants.Read, Tenants.Manage, Accounts.Read, Accounts.Manage, Recoveries.Manage, Legal.Manage, Operators.Manage, Audit.Read, Settings.Manage];

    public static IReadOnlyCollection<string> All { get; } =
    [
        Tenants.Read,
        Tenants.Manage,
        Accounts.Read,
        Accounts.Manage,
        Recoveries.Manage,
        Legal.Manage,
        Operators.Manage,
        Audit.Read,
        Jobs.Read,
        Settings.Manage,
        Assistant.Use,
        Assistant.Configure,
        Assistant.Read,
        WhatsApp.Manage,
        WhatsApp.Attend,
        Settings.Read,
        Integrations.Read,
        Integrations.Manage,
        Forms.ManageTemplates,
        Modules.Read,
        Modules.Manage,
        Helpdesk.Read,
        Helpdesk.Manage,
        Jobs.Manage,
        Jobs.Run,
        Jobs.Inspect,
        Jobs.Review,
        Jobs.Recover,
    ];

    /// <summary>
    /// Lo que incluye cada permiso de un operador que no sirve sin el «Ver» de su misma área (decisión 260): se administra
    /// desde el listado y la ficha, y los topes del asistente se fijan mirando su uso, como «Configurar el asistente» de la
    /// organización, que también lo consulta. Nunca de otra área.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyCollection<string>> Includes { get; } =
        new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal)
        {
            [Tenants.Manage] = [Tenants.Read],
            [Accounts.Manage] = [Accounts.Read],
            [Assistant.Configure] = [Assistant.Read],
            [Modules.Manage] = [Modules.Read],
            [Settings.Manage] = [Settings.Read],
            [Integrations.Manage] = [Integrations.Read],
            [Helpdesk.Manage] = [Helpdesk.Read],
            [Jobs.Manage] = [Jobs.Read],
            [Jobs.Run] = [Jobs.Read],
            [Jobs.Inspect] = [Jobs.Read],
            // Se interviene sobre un caso abierto, así que intervenir incluye poder abrirlo.
            [Jobs.Review] = [Jobs.Inspect, Jobs.Read],
            [Jobs.Recover] = [Jobs.Inspect, Jobs.Read],
        }.AsReadOnly();

    /// <summary>El catálogo de Plataforma con lo que incluye cada permiso; lo efectivo es <see cref="PermissionInclusions.Effective"/>.</summary>
    public static PermissionInclusions Inclusions { get; } = PermissionInclusions.Compose([All], Includes);
}
