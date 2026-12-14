using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Carga;

/// <summary>
/// La organización de la prueba de carga (E18, KAN-728) con varios operadores: el primero es el Dueño explícito que pide
/// <see cref="TenantSpaceProvisioner"/> y los demás reciben también el rol de sistema <see cref="SystemRoles.TenantAdmin"/>,
/// el único que cubre las rutas de organización que usan los escenarios (bandeja de WhatsApp, contactos y auditoría).
/// Solo en Testing.
/// </summary>
public static class LoadOrganizationStager
{
    public static async Task<Guid> StageAsync(IServiceProvider rootServices, string organizationName, TenantSettings settings,
        IReadOnlyList<Guid> operatorUserIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(operatorUserIds);
        if (operatorUserIds.Count == 0 || operatorUserIds.Distinct().Count() != operatorUserIds.Count)
            throw new ArgumentException("The load organization needs distinct operators.", nameof(operatorUserIds));
        await using var scope = rootServices.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (!services.GetRequiredService<IHostEnvironment>().IsEnvironment("Testing"))
            throw new InvalidOperationException("Load seeding requires Testing.");
        var business = Tenant.CreateBusiness(organizationName, requiresApproval: false);
        if (business.Activate().IsFailure)
            throw new InvalidOperationException("The load organization could not be activated.");
        var owner = operatorUserIds[0];
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        using (services.GetRequiredService<ITenantScope>().Enter(business.Id))
        {
            await unitOfWork.ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<TenantSpaceProvisioner>().Stage(business, settings, [.. operatorUserIds], owner);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct);
            if (operatorUserIds.Count == 1) return business.Id;
            var granted = await unitOfWork.ExecuteInTransactionAsync(async work =>
            {
                var tenantAdmin = await services.GetRequiredService<IRoleRepository>().GetByNameAsync(SystemRoles.TenantAdmin, work)
                    ?? throw new InvalidOperationException("The load organization has no administrator role.");
                var members = services.GetRequiredService<IMemberRepository>();
                var assignments = services.GetRequiredService<IRoleAssignmentRepository>();
                foreach (var userId in operatorUserIds.Skip(1))
                {
                    var member = await members.GetByUserIdAsync(userId, work)
                        ?? throw new InvalidOperationException("A load operator is not a member.");
                    var assigned = RoleAssignment.Assign(member.Id, tenantAdmin.Id, tenantAdmin.Scope, tenantAdmin.CompanyId, null);
                    if (assigned.IsFailure) return Result.Failure(assigned.Error);
                    assignments.Add(assigned.Value);
                }
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
            if (granted.IsFailure) throw new InvalidOperationException("The load operators could not be assigned.");
        }
        return business.Id;
    }
}
