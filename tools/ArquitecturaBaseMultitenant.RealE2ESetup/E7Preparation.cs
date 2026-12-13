using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.RealE2ESetup;

/// <summary>Preparación E7 independiente de los bindings WhatsApp del host privado.</summary>
internal static class E7Preparation
{
    public static async Task<(Guid BusinessId, Guid UserId)> PrepareAsync(IServiceProvider rootServices,
        Email email, CancellationToken cancellationToken)
    {
        var prepared = await CreateOwnerAsync(rootServices, email, "Empresa E2E", cancellationToken);
        await PublicSiteSetup.PrepareAsync(rootServices, cancellationToken);
        return prepared;
    }

    /// <summary>
    /// Una cuenta con su correo verificado, los documentos legales aceptados y su espacio Personal, Dueña de una organización
    /// nueva y activa con ese nombre. La usa la preparación E7 y, para otra organización, la orden «reports» del E2E de reportes.
    /// </summary>
    public static async Task<(Guid BusinessId, Guid UserId)> CreateOwnerAsync(IServiceProvider rootServices,
        Email email, string organizationName, CancellationToken cancellationToken)
    {
        var (userId, region) = await CreateAccountAsync(rootServices, email, cancellationToken);
        var businessId = await CreateOrganizationAsync(rootServices, organizationName, region, [userId], cancellationToken);
        return (businessId, userId);
    }

    /// <summary>
    /// Una cuenta con su correo verificado, los documentos legales aceptados y su espacio Personal. Devuelve también la
    /// configuración regional de ese espacio, que hereda la organización que la cuenta funda.
    /// </summary>
    public static async Task<(Guid UserId, AccountRegion Region)> CreateAccountAsync(IServiceProvider rootServices,
        Email email, CancellationToken cancellationToken)
    {
        await using var scope = rootServices.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var personalSpaces = services.GetRequiredService<IPersonalSpaceProvisioner>();
        var draft = await personalSpaces.PrepareAsync(null, null, cancellationToken);
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var users = services.GetRequiredService<IUserRepository>();
        var methods = services.GetRequiredService<ILoginMethodRepository>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var platformOperator = await services.GetRequiredService<UserManager<ApplicationUser>>()
            .FindByEmailAsync("e2e-operator@example.test");
        if (platformOperator is null || !platformOperator.IsPlatformOperator)
            throw new InvalidOperationException("The isolated platform operator has not been seeded.");

        var created = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var user = await users.CreateAsync("Cuenta E2E", draft.Culture, draft.TimeZoneId, ct);
            var method = LoginMethod.CreateEmail(user.Id, email);
            method.Verify(nowUtc);
            if (method.MakePrimary().IsFailure)
                throw new InvalidOperationException("The E2E login method could not become primary.");
            methods.Add(method);
            await users.SetPrimaryEmailAsync(user.Id, email, ct);
            var legal = services.GetRequiredService<ILegalRepository>();
            foreach (var kind in Enum.GetValues<LegalDocumentKind>())
            {
                var document = await legal.GetCurrentDocumentAsync(kind, nowUtc, ct)
                    ?? throw new InvalidOperationException("The E2E legal documents have not been seeded.");
                legal.AddAcceptance(LegalAcceptance.Create(user.Id, document, nowUtc, null, null));
                // El recorrido del operador comienza con los términos vigentes ya aceptados.
                // Los recorridos de identidad prueban por pantalla los documentos y sus nuevas versiones.
                if (!await legal.HasAcceptedAsync(platformOperator.Id, document.Id, ct))
                    legal.AddAcceptance(LegalAcceptance.Create(platformOperator.Id, document, nowUtc, null, null));
            }
            return Result.Success(user.Id);
        }, CommitPolicy.OnSuccess, cancellationToken);

        var tenantScope = services.GetRequiredService<ITenantScope>();
        using (tenantScope.Enter(draft.Tenant.Id))
        {
            await unitOfWork.ExecuteInTransactionAsync(ct =>
            {
                personalSpaces.Stage(draft, created.Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, cancellationToken);
        }

        return (created.Value, new AccountRegion(draft.Settings.DefaultCulture, draft.Settings.DefaultTimeZoneId,
            draft.Settings.DefaultCurrency));
    }

    /// <summary>Una organización nueva y activa con ese nombre, con esas cuentas como Dueñas. La orden «load» le suma varias.</summary>
    public static async Task<Guid> CreateOrganizationAsync(IServiceProvider rootServices, string organizationName,
        AccountRegion region, IReadOnlyCollection<Guid> ownerIds, CancellationToken cancellationToken)
    {
        await using var scope = rootServices.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var business = Tenant.CreateBusiness(organizationName, requiresApproval: false);
        if (business.Activate().IsFailure)
            throw new InvalidOperationException("The E2E organization could not be activated.");
        using (services.GetRequiredService<ITenantScope>().Enter(business.Id))
        {
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                services.GetRequiredService<TenantSpaceProvisioner>().Stage(business,
                    TenantSettings.Create(region.Culture, region.TimeZoneId, region.Currency), [.. ownerIds]);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, cancellationToken);
        }

        return business.Id;
    }

    /// <summary>La cultura, la zona y la moneda del espacio Personal de una cuenta nueva, que hereda la organización que funda.</summary>
    internal sealed record AccountRegion(string Culture, string TimeZoneId, string Currency)
    {
        public override string ToString() => nameof(AccountRegion);
    }
}
