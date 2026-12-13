using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Las filas que comparten las pruebas de «mismas consultas» de los listados de WhatsApp.</summary>
internal static class WhatsAppQueryCountSeed
{
    /// <summary>Más que la página más grande que se mide.</summary>
    internal const int Rows = 110;
    internal const string Zone = "America/Argentina/Buenos_Aires";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static PhoneNumber NewPhone() => PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;

    internal static DateTime NowUtc(ApiFactory factory) =>
        factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

    /// <summary>Guarda en el espacio de la organización o, sin ella, los datos de toda la instalación.</summary>
    internal static async Task SaveAsync(ApiFactory factory, Guid? tenantId, Action<IServiceProvider, ApplicationDbContext> add)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using IDisposable? tenant = tenantId is { } id ? services.GetRequiredService<ITenantScope>().Enter(id) : null;
        await CommitAsync(services, add);
    }

    /// <summary>Los vínculos con las personas son compartidos: se guardan con el acceso de la organización.</summary>
    internal static async Task SaveSharedAsync(ApiFactory factory, Guid organizationId, Action<IServiceProvider, ApplicationDbContext> add)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(organizationId, TenantKind.Business);
        await CommitAsync(services, add);
    }

    private static async Task CommitAsync(IServiceProvider services, Action<IServiceProvider, ApplicationDbContext> add)
    {
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            add(services, services.GetRequiredService<ApplicationDbContext>());
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    /// <summary>Una cuenta activa con su correo verificado.</summary>
    internal static ApplicationUser AddUser(ApplicationDbContext db, string name, DateTime nowUtc)
    {
        var user = ApplicationUser.Create(name, "es-AR", Zone, nowUtc).Value;
        var method = LoginMethod.CreateEmail(user.Id, Email.Create($"q{Guid.NewGuid():N}@example.test").Value);
        method.Verify(nowUtc);
        Assert.True(method.MakePrimary().IsSuccess);
        user.Email = method.Value;
        db.AddRange(user, method);
        return user;
    }

    /// <summary>Miembros activos con un rol que puede atender las dos bandejas.</summary>
    internal static async Task<IReadOnlyList<(Guid UserId, Guid MemberId)>> SeedAttendantsAsync(ApiFactory factory, Guid tenantId)
    {
        var members = new List<(Guid UserId, Guid MemberId)>(Rows);
        await SaveAsync(factory, tenantId, (_, db) =>
        {
            var nowUtc = NowUtc(factory);
            var role = Role.Create($"Atiende {Guid.NewGuid():N}"[..20], null, RoleScope.Organization, null,
                [Permissions.WhatsApp.Customers, Permissions.WhatsApp.Internal]).Value;
            db.Add(role);
            for (var index = 0; index < Rows; index++)
            {
                var user = AddUser(db, $"Persona {index:D3}", nowUtc);
                var member = Member.Invite(user.Id);
                Assert.True(member.Activate(nowUtc).IsSuccess);
                db.AddRange(member, RoleAssignment.Assign(member.Id, role.Id, RoleScope.Organization, null, null).Value);
                members.Add((user.Id, member.Id));
            }
        });
        return members;
    }

    /// <summary>Un número conectado de la organización o, sin ella, de Plataforma, con su cuenta de WhatsApp propia.</summary>
    internal static WhatsAppChannel NewChannel(Guid? organizationId, DateTime nowUtc)
    {
        var numberId = WhatsAppAttentionJourney.NewNumberId();
        return WhatsAppChannel.Connect(organizationId, null, numberId, "waba-" + numberId, NewPhone(), "Consultas", false, true,
            organizationId is null ? WhatsAppChannelSource.Configuration : WhatsAppChannelSource.Signup,
            organizationId is null ? WhatsAppChannel.PlatformUsageTimeZoneId : Zone, nowUtc);
    }

    internal static async Task<WhatsAppChannel> SeedChannelAsync(ApiFactory factory, Guid? organizationId)
    {
        var nowUtc = NowUtc(factory);
        var channel = NewChannel(organizationId, nowUtc);
        await SaveAsync(factory, null, (services, db) =>
        {
            services.GetRequiredService<ISecurityEventRepository>().Add(organizationId is { } id
                ? SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, id, "Prueba de consultas", nowUtc)
                : SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, "Prueba de consultas", nowUtc));
            db.Add(channel);
        });
        return channel;
    }

    internal static void AddApprovedState(ApplicationDbContext db, string wabaId, string metaName, string metaLanguage,
        WhatsAppTemplateCategory category, DateTime nowUtc)
    {
        var state = WhatsAppTemplateState.CreateIssued(wabaId, metaName, metaLanguage, category, nowUtc);
        state.RecordIssued("meta-" + Guid.NewGuid().ToString("N"), WhatsAppTemplateStatus.Approved, category, null, nowUtc);
        db.Add(state);
    }

    /// <summary>Plantillas de la organización aprobadas en la cuenta de WhatsApp de su número.</summary>
    internal static Task SeedTemplatesAsync(ApiFactory factory, Guid tenantId, string wabaId, WhatsAppTemplateCategory category) =>
        SaveAsync(factory, tenantId, (_, db) =>
        {
            var nowUtc = NowUtc(factory);
            var prefix = category == WhatsAppTemplateCategory.Marketing ? "Promo" : "Aviso";
            for (var index = 0; index < Rows; index++)
            {
                var template = WhatsAppTemplate.Create($"{prefix} {index:D3}", "es-AR", category, "Hola", []);
                db.Add(template);
                AddApprovedState(db, wabaId, template.MetaName, template.MetaLanguage, category, nowUtc);
            }
        });
}
