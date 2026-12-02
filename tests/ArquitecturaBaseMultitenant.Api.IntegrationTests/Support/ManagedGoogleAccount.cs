using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Una cuenta que solo tiene Google, con el correo de contacto en el dominio verificado de una organización que la
/// administra (ADR 0033) y la membresía activa. Sirve para probar las altas con ese correo.
/// </summary>
internal static class ManagedGoogleAccount
{
    internal sealed record Seeded(Guid TenantId, Guid UserId, string Address);

    internal static async Task<Seeded> SeedAsync(IServiceProvider root, string label, CancellationToken ct)
    {
        var domainText = $"{label}-{Guid.NewGuid():N}.example";
        var address = $"juan@{domainText}";
        var email = Email.Create(address).Value;
        var nowUtc = root.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var tenant = Tenant.CreateBusiness($"Acme {label}", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        Guid userId = Guid.Empty;
        Guid ownerId = Guid.Empty;

        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async work =>
        {
            var users = services.GetRequiredService<IUserRepository>();
            ownerId = (await users.CreateAsync("Dueño Acme", "es-AR", "America/Argentina/Buenos_Aires", work)).Id;
            userId = (await users.CreateAsync("Juan Google", "es-AR", "America/Argentina/Buenos_Aires", work)).Id;
            var google = LoginMethod.CreateGoogle(userId, $"google-sub-{Guid.NewGuid():N}", email);
            google.Verify(nowUtc);
            google.MakePrimary();
            google.AssignManagedByOrganization(tenant.Id);
            services.GetRequiredService<ILoginMethodRepository>().Add(google);
            await users.SetPrimaryEmailAsync(userId, email, work);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        using (services.GetRequiredService<ITenantScope>().Enter(tenant.Id))
        {
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(work =>
            {
                services.GetRequiredService<TenantSpaceProvisioner>().Stage(tenant,
                    TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"), [userId, ownerId], ownerId);
                var domain = TenantDomain.Create(tenant.Id, OrganizationEmailDomain.Create(domainText).Value,
                    $"token-{label}", nowUtc).Value;
                domain.Verify(nowUtc);
                services.GetRequiredService<ITenantDomainRepository>().Add(domain);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct);
        }

        return new Seeded(tenant.Id, userId, address);
    }

    /// <summary>
    /// Otra cuenta solo con Google con el mismo correo de contacto, cargada directo en la base: así queda cuando al
    /// entrar con un Google viejo se le completa el contacto sin mirar si otra cuenta ya lo tiene verificado.
    /// </summary>
    internal static async Task AddTwinAsync(IServiceProvider root, string address, CancellationToken ct)
    {
        var nowUtc = root.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async work =>
        {
            var userId = (await services.GetRequiredService<IUserRepository>().CreateAsync("Juan Google 2", "es-AR",
                "America/Argentina/Buenos_Aires", work)).Id;
            var google = LoginMethod.CreateGoogle(userId, $"google-sub-{Guid.NewGuid():N}", Email.Create(address).Value);
            google.Verify(nowUtc);
            google.MakePrimary();
            services.GetRequiredService<ILoginMethodRepository>().Add(google);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
    }

    /// <summary>La misma Api, con el ingreso interactivo con Google prendido o apagado (por defecto, apagado).</summary>
    internal static WebApplicationFactory<Program> Host(ApiFactory factory, bool googleEnabled) =>
        factory.WithWebHostBuilder(builder =>
        {
            if (!googleEnabled) return;
            builder.UseSetting("Authentication:Google:ClientId", "integration-client");
            builder.UseSetting("Authentication:Google:ClientSecret", "integration-client-secret");
        });
}
