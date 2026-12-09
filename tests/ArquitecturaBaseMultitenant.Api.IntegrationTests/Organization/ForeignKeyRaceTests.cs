using System.Diagnostics;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Companies;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

/// <summary>
/// El borrado de un rol y su asignación se ordenan por el lock del rol. El que guarda segundo recibe la misma
/// respuesta que si hubiera llegado después.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class ForeignKeyRaceTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Assigning_a_role_while_it_is_being_deleted_waits_and_answers_not_found()
    {
        var afterCount = new Hold();
        var owner = new Owner();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            Decorate<IRoleReader>(services, (provider, inner) => new HeldRoleReader(inner,
                provider.GetRequiredService<ApplicationDbContext>(), afterFind: null, afterCount));
            services.AddScoped<ICurrentUser>(_ => owner);
        }));
        var staged = await StageAsync(host.Services, owner, "Rol asignado al borrar", "rol-asignado-al-borrar");

        // El borrado ya tomó el lock y contó cero personas. La asignación espera su commit.
        afterCount.Arm();
        var deletion = Task.Run(() => DeleteRoleAsync(host.Services, staged), Ct);
        await afterCount.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        Task<Result> assignment;
        bool assignmentWaited;
        try
        {
            assignment = Task.Run(() => AddMemberAsync(host.Services, staged), Ct);
            assignmentWaited = await WaitsOnLockAsync(host.Services, afterCount.ProcessId, assignment);
        }
        finally
        {
            afterCount.Release();
        }
        var deleted = await deletion;
        var added = await assignment;

        Assert.True(assignmentWaited, "Asignar el rol no esperó al borrado en curso.");
        Assert.True(deleted.IsSuccess, deleted.IsFailure ? deleted.Error.Code : null);
        Assert.Equal(RoleErrors.NotFound, added.Error);
    }

    [Fact]
    public async Task Deleting_a_role_while_it_is_being_assigned_waits_and_answers_that_it_has_people()
    {
        var afterFind = new Hold();
        var owner = new Owner();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            Decorate<IRoleReader>(services, (provider, inner) => new HeldRoleReader(inner,
                provider.GetRequiredService<ApplicationDbContext>(), afterFind, afterCount: null));
            services.AddScoped<ICurrentUser>(_ => owner);
        }));
        var staged = await StageAsync(host.Services, owner, "Rol borrado al asignar", "rol-borrado-al-asignar");

        // La asignación tiene el lock compartido del rol. El borrado espera y comprueba la asignación ya guardada.
        afterFind.Arm();
        var adding = Task.Run(() => AddMemberAsync(host.Services, staged), Ct);
        await afterFind.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        Task<Result> deletion;
        bool deletionWaited;
        try
        {
            deletion = Task.Run(() => DeleteRoleAsync(host.Services, staged), Ct);
            deletionWaited = await WaitsOnLockAsync(host.Services, afterFind.ProcessId, deletion);
        }
        finally
        {
            afterFind.Release();
        }
        var added = await adding;
        var deleted = await deletion;

        Assert.True(deletionWaited, "Borrar el rol no esperó a la asignación en curso.");

        Assert.True(added.IsSuccess, added.IsFailure ? added.Error.Code : null);
        Assert.Equal(RoleErrors.HasUsersCode, deleted.Error.Code);
        Assert.Equal(ErrorType.Conflict, deleted.Error.Type);
        Assert.Equal(1, deleted.Error.Metadata![RoleErrors.UserCountKey]);
    }

    /// <summary>
    /// Si, antes de terminar, <paramref name="pending"/> queda esperando a la sesión <paramref name="holder"/>: un borrado de
    /// esta base aparece bloqueado por ella. Otra sesión bloqueada no cuenta.
    /// </summary>
    private static async Task<bool> WaitsOnLockAsync(IServiceProvider services, int holder, Task pending)
    {
        var waited = Stopwatch.StartNew();
        while (!pending.IsCompleted && waited.Elapsed < TimeSpan.FromSeconds(15))
        {
            await using var scope = services.CreateAsyncScope();
            var blocked = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.SqlQuery<int>(
                $"""SELECT count(*)::int AS "Value" FROM pg_stat_activity WHERE datname = current_database() AND {holder} = ANY(pg_blocking_pids(pid))""")
                .SingleAsync(Ct);
            if (blocked > 0) return true;
            await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
        }
        return false;
    }

    private static async Task<Result> DeleteRoleAsync(IServiceProvider provider, Staged staged)
    {
        await using var scope = provider.CreateAsyncScope();
        // Como un pedido con acceso Empresa a la organización.
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(staged.TenantId,
            TenantKind.Business);
        return await scope.ServiceProvider.GetRequiredService<IRoleService>()
            .DeleteAsync(new DeleteRoleRequest(staged.RoleId, staged.RoleVersion), Ct);
    }

    private static async Task<Result> AddMemberAsync(IServiceProvider provider, Staged staged)
    {
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(staged.TenantId,
            TenantKind.Business);
        return await scope.ServiceProvider.GetRequiredService<ICompanyMembershipService>()
            .AddAsync(new AddCompanyMemberRequest(staged.CompanyId, staged.MemberId, [staged.RoleId]), Ct);
    }

    // Una organización con su Dueña, una segunda persona sin empresa, una empresa y un rol que vale solo en ella. Desde que
    // existe, la Dueña es quien pide (ADR 0061: da lo que tiene).
    private static async Task<Staged> StageAsync(IServiceProvider provider, Owner owner, string name, string slug)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var ownerId = Guid.Empty;
        var personId = Guid.Empty;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var users = services.GetRequiredService<IUserRepository>();
            ownerId = (await users.CreateAsync(name, "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
            personId = (await users.CreateAsync("Paula Méndez", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        var tenant = Tenant.CreateBusiness(name, requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        Assert.True(tenant.SetSlug(TenantSlug.Create(slug).Value).IsSuccess);
        var company = Company.Create(Guid.CreateVersion7(), "Norte", null, "America/Argentina/Buenos_Aires").Value;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ICompanyRepository>().Add(company);
            services.GetRequiredService<TenantSpaceProvisioner>().Stage(tenant,
                TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"), [ownerId, personId], ownerId,
                company.Id);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        var memberId = Guid.Empty;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            memberId = (await services.GetRequiredService<IMemberRepository>().GetByUserIdAsync(personId, ct))!.Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        owner.UserId = ownerId;
        var roles = services.GetRequiredService<IRoleService>();
        var roleId = await roles.CreateAsync(new CreateRoleRequest("Lectura en Norte", null, RoleScope.SpecificCompany,
            company.Id, [Permissions.Company.Members.Read]), Ct);
        Assert.True(roleId.IsSuccess, roleId.IsFailure ? roleId.Error.Code : null);
        var role = await roles.GetAsync(roleId.Value, Ct);
        return new Staged(tenant.Id, company.Id, memberId, roleId.Value, role.Value.Version);
    }

    private static void Decorate<T>(IServiceCollection services, Func<IServiceProvider, T, T> decorate)
        where T : class
    {
        var descriptor = Assert.Single(services, item => item.ServiceType == typeof(T));
        services.Remove(descriptor);
        services.AddScoped(provider =>
            decorate(provider, (T)ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!)));
    }

    private sealed record Staged(Guid TenantId, Guid CompanyId, Guid MemberId, Guid RoleId, uint RoleVersion);

    /// <summary>Quien pide en los servicios del host de prueba: nadie hasta que se arma la organización.</summary>
    private sealed class Owner : ICurrentUser
    {
        public Guid? UserId { get; set; }
        public Domain.Users.Access? Access => Domain.Users.Access.Business;
    }

    /// <summary>Retiene al primer pedido que pasa después de armarla, hasta que el otro pedido termina.</summary>
    private sealed class Hold
    {
        private int _armed;

        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private TaskCompletionSource Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>La sesión de la base del pedido retenido, para saber a quién espera el otro.</summary>
        public int ProcessId { get; private set; }

        public void Arm() => Interlocked.Exchange(ref _armed, 1);

        public void Release() => Released.TrySetResult();

        public async Task PassAsync(Func<CancellationToken, Task<int>> session, CancellationToken cancellationToken)
        {
            if (Interlocked.Exchange(ref _armed, 0) == 0) return;
            ProcessId = await session(cancellationToken);
            Reached.TrySetResult();
            await Released.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        }
    }

    private sealed class HeldRoleReader(IRoleReader inner, ApplicationDbContext context, Hold? afterFind, Hold? afterCount)
        : IRoleReader
    {
        public Task<RoleFilterCountsResponse> CountFiltersAsync(string? search, CancellationToken cancellationToken) =>
            inner.CountFiltersAsync(search, cancellationToken);

        public async Task<RoleRow?> FindByIdAsync(Guid roleId, CancellationToken cancellationToken)
        {
            var role = await inner.FindByIdAsync(roleId, cancellationToken);
            if (afterFind is not null) await afterFind.PassAsync(SessionAsync, cancellationToken);
            return role;
        }

        private Task<int> SessionAsync(CancellationToken cancellationToken) =>
            context.Database.SqlQuery<int>($"""SELECT pg_backend_pid() AS "Value" """).SingleAsync(cancellationToken);

        public async Task<int> CountUsersAsync(Guid roleId, CancellationToken cancellationToken)
        {
            var count = await inner.CountUsersAsync(roleId, cancellationToken);
            if (afterCount is not null) await afterCount.PassAsync(SessionAsync, cancellationToken);
            return count;
        }

        public Task<bool> HasModuleAssignmentsAsync(Guid roleId, CancellationToken cancellationToken) =>
            inner.HasModuleAssignmentsAsync(roleId, cancellationToken);

        public Task<bool> ExistsByNameAsync(string name, Guid? companyId, Guid? excludedRoleId,
            CancellationToken cancellationToken) =>
            inner.ExistsByNameAsync(name, companyId, excludedRoleId, cancellationToken);

        public Task<IReadOnlyList<RoleRow>> ListAllAsync(CancellationToken cancellationToken) =>
            inner.ListAllAsync(cancellationToken);

        public Task<IReadOnlyList<RoleRow>> ListByIdsAsync(IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken) =>
            inner.ListByIdsAsync(roleIds, cancellationToken);

        public Task<PagedResult<RoleRow>> ListAsync(ListRolesRequest request, CancellationToken cancellationToken) =>
            inner.ListAsync(request, cancellationToken);

        public Task<IReadOnlyList<Guid>> ListOrganizationRoleIdsAsync(Guid userId,
            CancellationToken cancellationToken) => inner.ListOrganizationRoleIdsAsync(userId, cancellationToken);

        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>> ListCompanyRoleIdsAsync(Guid userId,
            CancellationToken cancellationToken) => inner.ListCompanyRoleIdsAsync(userId, cancellationToken);

        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> ListPermissionsByRoleAsync(
            IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken) =>
            inner.ListPermissionsByRoleAsync(roleIds, cancellationToken);

        public Task<IReadOnlyList<RoleHolderRow>> ListActiveHoldersAsync(Guid roleId, CancellationToken cancellationToken) =>
            inner.ListActiveHoldersAsync(roleId, cancellationToken);

        public Task<IReadOnlyList<RoleHolderRow>> ListActiveMembersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            inner.ListActiveMembersAsync(userIds, cancellationToken);
    }
}
