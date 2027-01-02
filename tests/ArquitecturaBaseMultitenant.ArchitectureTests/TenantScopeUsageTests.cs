using System.Data.Common;
using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Common.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Detecta entradas a un alcance de organización fuera de los adaptadores y altas autorizados. Protege el
/// punto donde se cambia el contexto de aislamiento.
/// </summary>
public sealed partial class TenantScopeUsageTests
{
    private const string TenantContext = "ArquitecturaBaseMultitenant.Infrastructure.Persistence.TenantContext";
    private const string TenantJobRunner = "ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.TenantJobRunner";
    private const string QueuedMessageRunner = "ArquitecturaBaseMultitenant.Infrastructure.Queues.QueuedMessageRunner";
    private const string OrganizationBrandLoader =
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers.OrganizationBrandLoader";
    private const string TenantSettingsLoader =
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers.TenantSettingsLoader";
    private const string AccountService = "ArquitecturaBaseMultitenant.Application.Services.Auth.AccountService";
    private const string ConnectService = "ArquitecturaBaseMultitenant.Application.Services.Auth.ConnectService";
    private const string ExternalLoginService = "ArquitecturaBaseMultitenant.Application.Services.Auth.ExternalLoginService";
    private const string AccountDeletionProcessingService = "ArquitecturaBaseMultitenant.Application.Services.Legal.AccountDeletionProcessingService";
    private const string InvitationService = "ArquitecturaBaseMultitenant.Application.Services.Invitations.InvitationService";
    private const string LoginCodeService = "ArquitecturaBaseMultitenant.Application.Services.Auth.LoginCodeService";
    private const string BusinessSignupService = "ArquitecturaBaseMultitenant.Application.Services.Auth.BusinessSignupService";
    // Abre el logo y el ícono de una página que ya se comprobó publicada, sin sesión.
    private const string PublicBrandResolver = "ArquitecturaBaseMultitenant.Application.Services.PublicSite.PublicBrandResolver";
    private const string PlatformActionGuard = "ArquitecturaBaseMultitenant.Application.Services.Platform.PlatformActionGuard";

    private static readonly Assembly[] ProductionAssemblies =
    [
        Assembly.Load("ArquitecturaBaseMultitenant.Application"),
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
        Assembly.Load("ArquitecturaBaseMultitenant.Api"),
    ];

    // Adaptadores de Infrastructure, servicios de entrada y PlatformActionGuard, que entra después de registrar el
    // SecurityEvent (multitenancy.md). Ningún otro helper entra: InvitationService entra antes de que sus helpers
    // lean la invitación. Cada clase declarada tiene que seguir entrando: la que ya no lo necesita sale de la lista.
    private static readonly HashSet<string> Declared = CreateDeclared();
    private static HashSet<string> CreateDeclared()
    {
        var declared = new HashSet<string>(StringComparer.Ordinal)
        {
            TenantJobRunner, OrganizationBrandLoader, TenantSettingsLoader, AccountService, ConnectService, ExternalLoginService,
            AccountDeletionProcessingService, BusinessSignupService, InvitationService, LoginCodeService, PlatformActionGuard,
            PublicBrandResolver,
        };
        ContributeTenantScopeCallers(declared);
        ContributeHelpdeskScopeCallers(declared);
        return declared;
    }
    static partial void ContributeTenantScopeCallers(HashSet<string> declared);
    static partial void ContributeHelpdeskScopeCallers(HashSet<string> declared);

    // Entradas que además fijan la clase del espacio (Business o Personal) con Enter(Guid, TenantKind).
    // Habilitar a alguien para Enter(Guid) no lo habilita para fijar la clase.
    private static readonly HashSet<string> DeclaredClassified = CreateDeclaredClassified();
    private static HashSet<string> CreateDeclaredClassified()
    {
        var declared = new HashSet<string>(StringComparer.Ordinal)
        {
            // La cola y la retención consultan el directorio global. La baja usa la clase leída al reclamar su trabajo.
            TenantJobRunner, AccountDeletionProcessingService,
            // Lee la organización antes de entrar, y bloquear una sin página crea su página pública.
            PlatformActionGuard,
            // La exportación resuelve el espacio Personal activo de la cuenta desde el índice global.
            "ArquitecturaBaseMultitenant.Infrastructure.Identity.PersonalDataExportSource",
        };
        ContributeClassifiedTenantScopeCallers(declared);
        ContributeHelpdeskClassifiedTenantScopeCallers(declared);
        return declared;
    }
    static partial void ContributeClassifiedTenantScopeCallers(HashSet<string> declared);
    static partial void ContributeHelpdeskClassifiedTenantScopeCallers(HashSet<string> declared);

    [Fact]
    public void Only_declared_adapters_and_signup_services_enter_a_tenant_scope()
    {
        var calls = ProductionAssemblies.SelectMany(CallSites.Calls).Where(IsEnterCall).ToArray();

        Assert.Equal(Declared.Order(StringComparer.Ordinal),
            calls.Select(call => call.Owner).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.Empty(UnauthorizedCallers(calls));
    }

    [Fact]
    public void Detector_rejects_an_undeclared_scope_entry()
    {
        var control = CallSites.Calls(typeof(TenantScopeUsageTests).Assembly)
            .Where(call => call.Owner == typeof(TenantScopeUsageTests).FullName
                && call.OwnerMethod == nameof(IllegalEntry))
            .ToArray();

        Assert.Contains(control, IsEnterCall);
        Assert.NotEmpty(UnauthorizedCallers(control));
    }

    [Fact]
    public void Only_declared_callers_enter_a_classified_tenant_scope()
    {
        var calls = ProductionAssemblies.SelectMany(CallSites.Calls).Where(IsClassifiedEnterCall).ToArray();

        Assert.Equal(DeclaredClassified.Order(StringComparer.Ordinal),
            calls.Select(call => call.Owner).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.Empty(UnauthorizedClassifiedCallers(calls));
    }

    [Fact]
    public void Detector_rejects_an_undeclared_classified_scope_entry_even_for_unclassified_scope_callers()
    {
        var control = CallSites.Calls(typeof(TenantScopeUsageTests).Assembly)
            .Where(call => call.Owner == typeof(TenantScopeUsageTests).FullName
                && call.OwnerMethod == nameof(IllegalClassifiedEntry))
            .ToArray();

        Assert.DoesNotContain(control, IsEnterCall);
        Assert.Contains(control, IsClassifiedEnterCall);
        Assert.NotEmpty(UnauthorizedClassifiedCallers(control));

        var declaredUnclassified = new CallSites.Call(
            TenantSettingsLoader,
            typeof(ITenantScope).FullName!,
            nameof(ITenantScope.Enter),
            ParameterCount: 1,
            OwnerMethod: "FindAsync");
        Assert.True(IsEnterCall(declaredUnclassified));
        Assert.Empty(UnauthorizedCallers([declaredUnclassified]));

        var simulatedClassified = declaredUnclassified with { ParameterCount = 2 };
        Assert.False(IsEnterCall(simulatedClassified));
        Assert.True(IsClassifiedEnterCall(simulatedClassified));
        Assert.Equal([$"{TenantSettingsLoader}.FindAsync"], UnauthorizedClassifiedCallers([simulatedClassified]));
    }

    private const string TenantResolutionMiddleware = "ArquitecturaBaseMultitenant.Api.Tenancy.TenantResolutionMiddleware";
    // El MCP fija la organización de la credencial autenticada, sin leer el tenant del pedido.
    private const string IntegrationCredentialMiddleware =
        "ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.IntegrationCredentialMiddleware";
    private const string LiveNoticeStreamAuthorizer = "ArquitecturaBaseMultitenant.Api.Notifications.LiveNoticeStreamAuthorizer";
    private const string RolePermissionCache = "ArquitecturaBaseMultitenant.Infrastructure.Caching.RolePermissionCache";
    // ADR 0068 §5 y 0074: el alcance de solo lectura de las capacidades copia en su scope propio la organización que fijó el
    // acceso de la petición; nunca entra con Enter.
    private const string CapabilityReadOnlyScope = "ArquitecturaBaseMultitenant.Infrastructure.Capabilities.CapabilityReadOnlyScope";

    // Fijan la organización y su clase (Business o Personal) al inicializar un scope propio con SetFromAccess: la
    // petición autenticada, el stream antes de revalidar permisos y los workers que escriben datos compartidos (engagement). Enter(Guid) deja la
    // clase en null y Enter(Guid, TenantKind) tiene su propia lista controlada arriba (multitenancy.md).
    private static readonly HashSet<string> AccessInitializers = CreateAccessInitializers();
    private static HashSet<string> CreateAccessInitializers()
    {
        var declared = new HashSet<string>(StringComparer.Ordinal)
        {
            TenantResolutionMiddleware, IntegrationCredentialMiddleware, LiveNoticeStreamAuthorizer,
            RolePermissionCache, CapabilityReadOnlyScope,
        };
        ContributeAccessInitializerCallers(declared);
        return declared;
    }
    static partial void ContributeAccessInitializerCallers(HashSet<string> declared);

    [Fact]
    public void Only_declared_callers_set_the_tenant_from_an_access()
    {
        var calls = ProductionAssemblies.SelectMany(CallSites.Calls)
            .Where(IsSetFromAccessCall)
            .Where(call => call.Owner != TenantContext)
            .ToArray();

        Assert.Equal(AccessInitializers.Order(StringComparer.Ordinal),
            calls.Select(call => call.Owner).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Detector_rejects_an_undeclared_access_initializer()
    {
        var control = CallSites.Calls(typeof(TenantScopeUsageTests).Assembly)
            .Where(call => call.Owner == typeof(TenantScopeUsageTests).FullName && call.OwnerMethod == nameof(IllegalAccess))
            .ToArray();

        Assert.Contains(control, IsSetFromAccessCall);
        Assert.DoesNotContain(control.Select(call => call.Owner), AccessInitializers.Contains);
    }

    private const string IntegrationFeedbackRetentionJob =
        "ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.BackgroundJobs.IntegrationFeedbackRetentionJob";
    private const string InvitationRetentionJob =
        "ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.InvitationRetentionJob";
    private const string OutboxRetentionJob =
        "ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.OutboxRetentionJob";
    private const string OutboxDeliveryProcessor =
        "ArquitecturaBaseMultitenant.Infrastructure.Messaging.OutboxDeliveryProcessor";
    private const string OutboxSettlementNotifier =
        "ArquitecturaBaseMultitenant.Infrastructure.Messaging.OutboxSettlementNotifier";
    private const string IdempotencyCleanupJob =
        "ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.IdempotencyCleanupJob";

    // Trabajos declarados que recorren organizaciones con TenantJobRunner, y el ejecutor de la cola, que entra por él a la
    // organización de cada mensaje (ADR 0076 §4). Evita que cualquier clase de Infrastructure entre a una organización a
    // través del runner sin figurar en este inventario. Cada módulo aporta los suyos.
    private static readonly HashSet<string> TenantJobRunnerCallers = CreateTenantJobRunnerCallers();
    private static HashSet<string> CreateTenantJobRunnerCallers()
    {
        var declared = new HashSet<string>(StringComparer.Ordinal)
        {
            // Trabajo 4: al arrancar, vuelve a dejar el aviso de los vencimientos en las organizaciones que tienen alguno.
            "ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.InvitationExpirySafetyNetParticipant",
            // Trabajo 10: al arrancar, vuelve a dejar el aviso de las credenciales sin avisar en las organizaciones que tienen alguna.
            "ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.IntegrationCredentialExpirySafetyNetParticipant",
            IntegrationFeedbackRetentionJob,
            InvitationRetentionJob,
            OutboxRetentionJob,
            OutboxDeliveryProcessor,
            "ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email.EmailChannelSender",
            OutboxSettlementNotifier,
            "ArquitecturaBaseMultitenant.Infrastructure.Files.StoredFileSafetyNetJob",
            IdempotencyCleanupJob,
            "ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.RateLimitCounterCleanupJob",
            QueuedMessageRunner,
            // El turno común procesa cada ítem en un scope propio de la organización del turno (ADR 0080).
            "ArquitecturaBaseMultitenant.Infrastructure.Queues.OrganizationTurnConsumer`1",
        };
        ContributeWhatsAppTenantJobRunnerCallers(declared);
        ContributeAssistantTenantJobRunnerCallers(declared);
        ContributeFormsTenantJobRunnerCallers(declared);
        ContributeHelpdeskTenantJobRunnerCallers(declared);
        return declared;
    }
    static partial void ContributeWhatsAppTenantJobRunnerCallers(HashSet<string> declared);
    static partial void ContributeAssistantTenantJobRunnerCallers(HashSet<string> declared);
    static partial void ContributeFormsTenantJobRunnerCallers(HashSet<string> declared);
    static partial void ContributeHelpdeskTenantJobRunnerCallers(HashSet<string> declared);

    [Fact]
    public void Only_declared_workers_use_TenantJobRunner()
    {
        var calls = ProductionAssemblies.SelectMany(CallSites.Calls)
            .Where(IsTenantJobRunnerCall)
            .Where(call => call.Owner != TenantJobRunner)
            .ToArray();

        Assert.Equal(TenantJobRunnerCallers.Order(StringComparer.Ordinal),
            calls.Select(call => call.Owner).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Detector_rejects_an_undeclared_TenantJobRunner_caller()
    {
        var control = CallSites.Calls(typeof(TenantScopeUsageTests).Assembly)
            .Where(call => call.Owner == typeof(TenantScopeUsageTests).FullName
                && call.OwnerMethod == nameof(IllegalJobRunnerCall))
            .ToArray();

        Assert.Contains(control, IsTenantJobRunnerCall);
        Assert.DoesNotContain(control.Select(call => call.Owner), TenantJobRunnerCallers.Contains);
    }

    // Desde Domain, el método de la entidad llama a PartyPolicy con la clase y la organización que le pasa el servicio
    // desde ITenantContext (Deal.Transition, personal.md); desde Application, Infrastructure o Api, solo ActivePartyPolicy,
    // que las toma de ITenantContext. Nadie declara la parte: la sobrecarga que la recibe es privada.
    [Fact]
    public void Outside_domain_only_ActivePartyPolicy_calls_PartyPolicy_and_only_its_tenant_kind_overload_is_public()
    {
        var calls = ProductionAssemblies
            .Where(assembly => assembly != typeof(PartyPolicy).Assembly)
            .SelectMany(CallSites.Calls)
            .Where(IsPartyPolicyCall)
            .ToArray();

        Assert.Equal([typeof(ActivePartyPolicy).FullName!],
            calls.Select(call => call.Owner).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));

        var publicRequire = Assert.Single(typeof(PartyPolicy).GetMethods(BindingFlags.Public | BindingFlags.Static));
        Assert.Equal(typeof(TenantKind?), publicRequire.GetParameters()[1].ParameterType);
    }

    [Fact]
    public void Detector_rejects_direct_PartyPolicy_call_outside_ActivePartyPolicy()
    {
        var control = CallSites.Calls(typeof(TenantScopeUsageTests).Assembly)
            .Where(call => call.Owner == typeof(TenantScopeUsageTests).FullName
                && call.OwnerMethod == nameof(IllegalPartyPolicyCall))
            .ToArray();

        Assert.Contains(control, IsPartyPolicyCall);
        Assert.DoesNotContain(control.Select(call => call.Owner),
            owner => owner == typeof(ActivePartyPolicy).FullName);
    }

    // TenantConnectionInterceptor fija app.tenant_id cuando EF abre la conexión del contexto, y salir de un alcance no la
    // toca: una conexión abierta a mano adentro que siguiera abierta afuera dejaría la sesión con la organización de
    // adentro. TenantContext rechaza entrar con la conexión abierta; para salir, nadie la abre a mano: EF la abre y la
    // cierra en cada consulta, y la transacción del límite la retiene solo mientras dura. Una conexión propia (la de
    // IdempotencyStore o RuntimeRoleValidator) sí se abre: la que no se puede abrir es la de GetDbConnection(). Como el IL
    // no dice de dónde vino la conexión que se abre, un tipo que pide GetDbConnection() no abre ninguna.
    [Fact]
    public void Production_never_opens_the_application_context_connection_by_hand()
    {
        var calls = ProductionAssemblies.SelectMany(CallSites.Calls).ToArray();

        Assert.Contains(calls, IsContextConnectionRequest);
        Assert.Contains(calls, IsDbConnectionOpen);
        Assert.Empty(ManualContextConnectionOpens(calls));
    }

    [Fact]
    public void Detector_rejects_opening_the_context_connection_by_hand_and_allows_an_own_connection()
    {
        string[] probes =
        [
            typeof(TenantScopeUsageTests).FullName!, typeof(ContextConnectionOpener).FullName!, typeof(OwnConnectionOpener).FullName!,
        ];
        var control = CallSites.Calls(typeof(TenantScopeUsageTests).Assembly)
            .Where(call => probes.Contains(call.Owner, StringComparer.Ordinal))
            .ToArray();

        Assert.Equal(
        [
            $"{typeof(ContextConnectionOpener).FullName}.{nameof(ContextConnectionOpener.OpenAsync)}",
            $"{typeof(TenantScopeUsageTests).FullName}.{nameof(IllegalOpenConnection)}",
            $"{typeof(TenantScopeUsageTests).FullName}.{nameof(IllegalOpenConnectionAsync)}",
        ], ManualContextConnectionOpens(control));
        Assert.Contains(control, call => call.Owner == typeof(OwnConnectionOpener).FullName && IsDbConnectionOpen(call));
    }

    private static string[] ManualContextConnectionOpens(IReadOnlyCollection<CallSites.Call> calls)
    {
        var contextConnectionOwners = calls.Where(IsContextConnectionRequest)
            .Select(call => call.Owner)
            .ToHashSet(StringComparer.Ordinal);

        return
        [
            .. calls.Where(call => IsEfConnectionOpen(call)
                    || IsDbConnectionOpen(call) && contextConnectionOwners.Contains(call.Owner))
                .Select(call => $"{call.Owner}.{call.OwnerMethod}")
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
    }

    private const string RelationalFacadeExtensions = "Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions";

    private static bool IsEfConnectionOpen(CallSites.Call call) =>
        call.DeclaringType == RelationalFacadeExtensions && call.Method is "OpenConnection" or "OpenConnectionAsync"
        || call.DeclaringType.StartsWith("Microsoft.EntityFrameworkCore.Storage.", StringComparison.Ordinal)
            && call.Method is "Open" or "OpenAsync";

    private static bool IsContextConnectionRequest(CallSites.Call call) =>
        call.DeclaringType == RelationalFacadeExtensions && call.Method == "GetDbConnection";

    private static bool IsDbConnectionOpen(CallSites.Call call) =>
        call.Method is "Open" or "OpenAsync"
        && call.DeclaringType is "System.Data.Common.DbConnection" or "System.Data.IDbConnection" or "Npgsql.NpgsqlConnection";

    private static void IllegalOpenConnection(DbContext context) => context.Database.OpenConnection();

    private static Task IllegalOpenConnectionAsync(DbContext context, CancellationToken cancellationToken) =>
        context.Database.OpenConnectionAsync(cancellationToken);

    private static bool IsSetFromAccessCall(CallSites.Call call) =>
        call.Method == nameof(ITenantAccessInitializer.SetFromAccess) && call.DeclaringType is not null
        && (call.DeclaringType == typeof(ITenantAccessInitializer).FullName || call.DeclaringType == TenantContext);

    private static bool IsTenantJobRunnerCall(CallSites.Call call) =>
        call.DeclaringType == TenantJobRunner;

    private static bool IsPartyPolicyCall(CallSites.Call call) =>
        call.Method == nameof(PartyPolicy.Require)
        && call.DeclaringType == typeof(PartyPolicy).FullName;

    private static void IllegalAccess(ITenantAccessInitializer initializer) =>
        initializer.SetFromAccess(Guid.Empty, TenantKind.Business);

    private static Task IllegalJobRunnerCall(
        ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.TenantJobRunner runner,
        CancellationToken cancellationToken) =>
        runner.RunForTenantAsync(Guid.Empty, (_, _) => Task.CompletedTask, cancellationToken);

    private static void IllegalPartyPolicyCall(IConsumerBusinessShared shared) =>
        _ = PartyPolicy.Require(shared, TenantKind.Personal, Guid.Empty, Party.Consumer);

    private static bool IsAnyEnterCall(CallSites.Call call) =>
        call.Method == nameof(ITenantScope.Enter)
        && call.DeclaringType is not null
        && (call.DeclaringType == typeof(ITenantScope).FullName || call.DeclaringType == TenantContext);

    private static bool IsEnterCall(CallSites.Call call) =>
        IsAnyEnterCall(call) && call.ParameterCount == 1;

    private static bool IsClassifiedEnterCall(CallSites.Call call) =>
        IsAnyEnterCall(call) && call.ParameterCount == 2;

    private static string[] UnauthorizedCallers(IEnumerable<CallSites.Call> calls) =>
        [.. calls.Where(IsEnterCall)
            .Where(call => !Declared.Contains(call.Owner))
            .Select(call => $"{call.Owner}.{call.OwnerMethod}")
            .Distinct(StringComparer.Ordinal)];

    private static string[] UnauthorizedClassifiedCallers(IEnumerable<CallSites.Call> calls) =>
        [.. calls.Where(IsClassifiedEnterCall)
            .Where(call => !DeclaredClassified.Contains(call.Owner))
            .Select(call => $"{call.Owner}.{call.OwnerMethod}")
            .Distinct(StringComparer.Ordinal)];

    private static IDisposable IllegalEntry(ITenantScope scope) => scope.Enter(Guid.Empty);

    private static IDisposable IllegalClassifiedEntry(ITenantScope scope) =>
        scope.Enter(Guid.Empty, TenantKind.Business);
}

// Sondas de ManualContextConnectionOpens: tipos de nivel superior, porque la regla mira el tipo entero.
file static class ContextConnectionOpener
{
    internal static Task OpenAsync(DbContext context, CancellationToken cancellationToken) =>
        context.Database.GetDbConnection().OpenAsync(cancellationToken);
}

file static class OwnConnectionOpener
{
    internal static Task OpenAsync(DbConnection connection, CancellationToken cancellationToken) =>
        connection.OpenAsync(cancellationToken);
}
