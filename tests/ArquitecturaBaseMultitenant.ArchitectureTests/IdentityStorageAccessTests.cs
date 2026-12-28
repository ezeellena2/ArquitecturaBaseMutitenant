using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Comprueba que solo los adaptadores autorizados lean los conjuntos globales de identidad. Evita ampliar
/// accidentalmente el acceso a cuentas o métodos de ingreso.
/// </summary>
public sealed partial class IdentityStorageAccessTests
{
    private const string Infrastructure = "ArquitecturaBaseMultitenant.Infrastructure.";
    private static readonly string[] AllowedReaders =
    [
        Infrastructure + "Identity.SignInService",
        Infrastructure + "Identity.UserLookup",
        Infrastructure + "Identity.UserDisplayNameReader", // Batch names for an authorized page; omits accounts whose deletion began.
        Infrastructure + "Identity.UserStatusReader",
        // La entrada de exportación verifica cuenta y espacio. Solo la fuente del núcleo lee los contactos y los ingresos.
        Infrastructure + "Identity.PersonalDataExportSource",
        Infrastructure + "Identity.AccountDataExportSource",
        // E11: si un teléfono es un método Phone verificado de un miembro activo de la organización actual (Internos).
        Infrastructure + "Identity.ActiveMemberPhoneReader",
        // E14 (B8): solo el código de idioma de la cuenta activa que recibe un formulario, por id o teléfono verificado (T6 y T10).
        Infrastructure + "Identity.AccountCultureReader",
        // E11: nombre y correo principal de operadores de Plataforma, en lote, para una página autorizada (equipos de
        // WhatsApp de Plataforma); nada de personas ni de cuentas cuya baja empezó. Los módulos no leen identidad.
        Infrastructure + "Identity.PlatformOperatorDisplayReader",
        Infrastructure + "Persistence.Readers.LoginMethodReader",
        Infrastructure + "Persistence.Readers.LegalReader",
        Infrastructure + "Persistence.Readers.AccountDeletionTenantReader",
        Infrastructure + "Persistence.Readers.ConsumerDataRetentionReader",
        Infrastructure + "Persistence.Repositories.ConsumerDataRetentionRepository",
        Infrastructure + "Identity.Deletion.EngagementDeletionParticipant",
        Infrastructure + "Identity.Deletion.LegalAcceptanceDeletionParticipant",
        Infrastructure + "Persistence.Readers.LoginMethodMembershipReader",
        Infrastructure + "Persistence.Readers.MemberReader",
        // E12: el directorio de miembros de los catálogos: solo el nombre visible de una cuenta activa, nunca correos ni
        // métodos de ingreso; lo usa Forms por IMemberDirectoryReader (C2).
        Infrastructure + "Persistence.Readers.MemberDirectoryReader",
        Infrastructure + "Persistence.Readers.InvitationReader",
        Infrastructure + "Persistence.Readers.UserTenantAccessReader",
        Infrastructure + "Persistence.Readers.LoginInvitationReader",
        Infrastructure + "Persistence.Readers.PlatformReader",
        Infrastructure + "Persistence.Readers.PlatformAccountReader",
        Infrastructure + "Persistence.Readers.AccountRecoveryReader",
        Infrastructure + "Persistence.Readers.SecurityEventReader",
        Infrastructure + "Persistence.Readers.CompanyAdminReader",
        Infrastructure + "Persistence.Readers.CompanyMembershipReader",
        // La búsqueda de personas de Usuarios y Miembros de empresa: nombre y correos verificados.
        Infrastructure + "Persistence.Readers.MemberSearch",
        // El nombre y el correo verificado principal que muestran Usuarios y Miembros de empresa.
        Infrastructure + "Persistence.Readers.MemberContactProjection",
        // Los lectores de Plataforma resuelven solo el nombre de actores que conservan la cuenta.
        Infrastructure + "Persistence.Readers.ModuleOfferReader",
        Infrastructure + "Persistence.Readers.PlatformModuleRequestReader",
        Infrastructure + "Persistence.Readers.OrganizationAuditReader",
        Infrastructure + "Persistence.Readers.OrganizationUserReader",
        Infrastructure + "Persistence.Readers.TenantDomainReader",
        Infrastructure + "Persistence.Repositories.LegalRepository",
        Infrastructure + "Persistence.Repositories.LoginAuditRepository",
        Infrastructure + "Persistence.Repositories.LoginCodeRepository",
        Infrastructure + "Persistence.Repositories.LoginMethodRepository",
        Infrastructure + "Persistence.Repositories.PlatformPermissionAssignmentRepository",
        Infrastructure + "Persistence.Repositories.UserRepository",
        Infrastructure + "Persistence.Repositories.AccountDeletionRepository",
        Infrastructure + "Persistence.Seed.PlatformSeeder",
    ];

    private static readonly HashSet<string> IdentitySetGetters = new(StringComparer.Ordinal)
    {
        "get_Users", "get_LoginMethods", "get_LoginCodes", "get_LoginAudits",
        "get_LegalAcceptances", "get_UserTenantAccesses",
        "get_LoginInvitations",
        "get_ConsumerDataRetentions",
    };

    private static readonly HashSet<string> IdentityEntityTypes = new(StringComparer.Ordinal)
    {
        "ArquitecturaBaseMultitenant.Infrastructure.Identity.ApplicationUser",
        "ArquitecturaBaseMultitenant.Domain.Authentication.LoginMethod",
        "ArquitecturaBaseMultitenant.Domain.Authentication.LoginCode",
        "ArquitecturaBaseMultitenant.Domain.Authentication.LoginAudit",
        "ArquitecturaBaseMultitenant.Domain.Legal.LegalAcceptance",
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.AccessIndex.UserTenantAccess",
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.AccessIndex.LoginInvitation",
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.AccessIndex.MemberAccessRole",
        "ArquitecturaBaseMultitenant.Domain.Legal.ConsumerDataRetention",
    };

    [Fact]
    public void Only_declared_adapters_read_global_identity_sets_through_getters_or_Set()
    {
        var readers = IdentityCalls(CallSites.Calls(typeof(ApplicationDbContext).Assembly))
            .Where(call => call.Owner != typeof(ApplicationDbContext).FullName)
            .Select(call => call.Owner)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(AllowedReaders.Order(StringComparer.Ordinal), readers);
    }

    [Fact]
    public void Modules_do_not_access_global_identity_tables_through_SQL()
    {
        // Los literales compilados incluyen el SQL interpolado, sin comentarios ni escapes de C#.
        var tables = ArchitectureModel.EntityTypes()
            .Where(entity => entity.ClrType.FullName is { } name && IdentityEntityTypes.Contains(name))
            .Select(entity => $"\"{entity.GetTableName()}\"")
            .Distinct(StringComparer.Ordinal).ToArray();
        Assert.Contains("\"AspNetUsers\"", tables);
        var literals = CallSites.Literals(typeof(ApplicationDbContext).Assembly);
        Assert.Contains(literals, literal => literal.Owner == Infrastructure + "Identity.UserStatusReader"
            && literal.Value.Contains("\"AspNetUsers\"", StringComparison.Ordinal));
        var violations = literals.Where(literal => literal.Owner.StartsWith(Infrastructure + "Modules.", StringComparison.Ordinal))
            .SelectMany(literal => tables.Where(table => literal.Value.Contains(table, StringComparison.Ordinal))
                .Select(table => $"{literal.Owner} -> {table}"))
            .Distinct(StringComparer.Ordinal);
        Assert.Empty(violations);
    }

    [Fact]
    public void Detector_catches_underscore_context_and_generic_Set_without_matching_other_sets()
    {
        var calls = IdentityCalls(CallSites.Calls(typeof(IdentityStorageAccessTests).Assembly))
            .Where(call => call.Owner == typeof(IdentityStorageProbe).FullName)
            .ToArray();

        Assert.Contains(calls, call => call.OwnerMethod == nameof(IdentityStorageProbe.ReadUsers)
            && call.Method == "get_Users");
        Assert.Contains(calls, call => call.OwnerMethod == nameof(IdentityStorageProbe.ReadLoginMethods)
            && call.Method == "Set");
        Assert.Contains(calls, call => call.OwnerMethod == nameof(IdentityStorageProbe.ReadLoginCodes)
            && call.Method == "Set");
        Assert.DoesNotContain(calls, call => call.OwnerMethod == nameof(IdentityStorageProbe.ReadTenants));
    }

    [Fact]
    public void Global_login_method_lookup_by_value_lives_only_in_identity()
    {
        var persistence = Path.Combine(SolutionRoot.FullPath, "src",
            "ArquitecturaBaseMultitenant.Infrastructure", "Persistence");
        var files = Directory.EnumerateFiles(persistence, "*.cs", SearchOption.AllDirectories)
            .Where(file => file.Contains(Path.DirectorySeparatorChar + "Repositories" + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal)
                || file.Contains(Path.DirectorySeparatorChar + "Readers" + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal));

        Assert.DoesNotContain(files, file => GlobalMethodValueLookup().IsMatch(File.ReadAllText(file)));
    }

    private static CallSites.Call[] IdentityCalls(IEnumerable<CallSites.Call> calls) =>
        [.. calls.Where(IsIdentityCall)];

    private static bool IsIdentityCall(CallSites.Call call)
    {
        if (IdentitySetGetters.Contains(call.Method))
        {
            return call.DeclaringType == typeof(ApplicationDbContext).FullName
                || call.Method == "get_Users" &&
                (call.DeclaringType.Contains("IdentityUserContext", StringComparison.Ordinal)
                    || call.DeclaringType.Contains("UserManager", StringComparison.Ordinal));
        }

        return call.Method == "Set"
            && call.DeclaringType.Contains("DbContext", StringComparison.Ordinal)
            && call.GenericArguments is { } arguments
            && arguments.Any(IdentityEntityTypes.Contains);
    }

    [GeneratedRegex(@"\bmethod\.(?:Value|NormalizedValue)\s*==")]
    private static partial Regex GlobalMethodValueLookup();
}

internal sealed class IdentityStorageProbe(ApplicationDbContext context)
{
    public IQueryable<ApplicationUser> ReadUsers() => context.Users;

    public IQueryable<LoginMethod> ReadLoginMethods() => context.Set<LoginMethod>();
    public IQueryable<LoginCode> ReadLoginCodes() => context.Set<LoginCode>();

    public IQueryable<ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant> ReadTenants() => context.Tenants;
}
