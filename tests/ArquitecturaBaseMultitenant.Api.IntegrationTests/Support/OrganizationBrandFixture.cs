using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>Guarda elecciones desde un ámbito nuevo por sesión, con la misma unidad de trabajo que usa el editor.</summary>
internal static class OrganizationBrandFixture
{
    public static async Task<(Guid TenantId, Guid UserId)> CreateAsync(IServiceProvider root, CancellationToken ct)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var tenant = Tenant.CreateBusiness("Acme", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        var userId = Guid.Empty;
        var created = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            services.GetRequiredService<ITenantRepository>().Add(tenant);
            userId = (await services.GetRequiredService<IUserRepository>()
                .CreateAsync("Lucía Fernández", "es-AR", "UTC", token)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(created.IsSuccess);
        return (tenant.Id, userId);
    }

    public static async Task<uint> SaveAsync(IServiceProvider root, Guid tenantId, uint version, string? primary,
        CancellationToken ct, Guid? userId = null, Guid? integration = null)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var repository = services.GetRequiredService<IOrganizationBrandRepository>();
        var colors = new BrandColorChoices(primary is null ? null : BrandColor.Create(primary).Value);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var brand = await repository.GetCurrentAsync(version, token);
            if (brand is null)
            {
                brand = OrganizationBrand.Create(colors, BrandFont.Default);
                repository.Add(brand);
            }
            else brand.Update(colors, BrandFont.Default);

            await repository.SaveRevisionAsync(brand, userId, integration, DateTime.UnixEpoch, token);
            return Result.Success(brand);
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess);
        return saved.Value.Version;
    }
}
