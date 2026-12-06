using System.Diagnostics;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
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
/// KAN-311: el orden de los locks es «primero la cuenta, después el miembro». Sumar a alguien a una empresa toma los locks del
/// miembro dos veces en la misma transacción (el servicio y el writer); si en el medio la persona vincula su cuenta, la segunda
/// vez no puede tomar el lock de esa cuenta teniendo ya el del miembro, o choca con quien lo quita de la organización, que tiene
/// la cuenta y espera al miembro, y PostgreSQL corta a uno de los dos por bloqueo mutuo (40P01).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class CompanyMemberLockOrderTests(ApiFactory factory)
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Linking_the_account_while_adding_to_a_company_does_not_deadlock_with_removing_from_the_organization()
    {
        var afterMemberLock = new Hold();
        var owner = new Owner();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var descriptor = Assert.Single(services, item => item.ServiceType == typeof(IMemberRepository));
            services.Remove(descriptor);
            services.AddScoped<IMemberRepository>(provider => new HeldMemberRepository(
                (IMemberRepository)ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!),
                provider.GetRequiredService<ApplicationDbContext>(), afterMemberLock));
            services.AddScoped<ICurrentUser>(_ => owner);
        }));
        var staged = await StageAsync(host.Services, owner);

        // El alta toma el lock del miembro, todavía sin cuenta, y queda retenida antes de volver a tomarlo.
        afterMemberLock.Arm();
        var adding = Task.Run(() => AddToCompanyAsync(host.Services, staged), Ct);
        await Task.WhenAny(afterMemberLock.Reached.Task, adding).WaitAsync(Patience, Ct);
        Assert.True(afterMemberLock.Reached.Task.IsCompleted, "The addition never took the member lock.");

        // La persona acepta su invitación y su cuenta queda vinculada; la baja toma la cuenta y espera al miembro.
        var version = await LinkAccountAsync(host.Services, staged);
        var removing = Task.Run(() => RemoveFromOrganizationAsync(host.Services, staged, version), Ct);
        await WaitUntilBlockedAsync(host.Services, afterMemberLock.ProcessId, removing);
        Assert.False(removing.IsCompleted, "The removal did not wait for the member lock.");

        afterMemberLock.Release();
        await Task.WhenAll(adding, removing).ContinueWith(_ => { }, Ct, TaskContinuationOptions.None,
            TaskScheduler.Default).WaitAsync(Patience, Ct);

        // En serie: la alta guarda primero y la baja, que esperaba, quita al miembro después.
        Assert.True(adding.IsCompletedSuccessfully, adding.Exception?.ToString());
        Assert.True(removing.IsCompletedSuccessfully, removing.Exception?.ToString());
        Assert.True(adding.Result.IsSuccess, adding.Result.IsFailure ? adding.Result.Error.Code : null);
        Assert.True(removing.Result.IsSuccess, removing.Result.IsFailure ? removing.Result.Error.Code : null);
    }

    private static async Task<Result> AddToCompanyAsync(IServiceProvider provider, Staged staged)
    {
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(staged.TenantId,
            TenantKind.Business);
        return await scope.ServiceProvider.GetRequiredService<ICompanyMembershipService>()
            .AddAsync(new AddCompanyMemberRequest(staged.CompanyId, staged.MemberId, [staged.RoleId]), Ct);
    }

    private static async Task<Result> RemoveFromOrganizationAsync(IServiceProvider provider, Staged staged, uint version)
    {
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(staged.TenantId,
            TenantKind.Business);
        return await scope.ServiceProvider.GetRequiredService<IOrganizationUserService>()
            .RemoveAsync(staged.MemberId, version, Ct);
    }

    // Lo que deja la aceptación de la invitación en el miembro: su cuenta, sin el lock «member» que retiene el alta.
    private static async Task<uint> LinkAccountAsync(IServiceProvider provider, Staged staged)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(staged.TenantId);
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var members = services.GetRequiredService<IMemberRepository>();
        var linked = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var member = (await members.GetByIdAsync(staged.MemberId, ct))!;
            var assigned = member.AssignUser(staged.PersonId);
            if (assigned.IsFailure) return assigned;
            members.MarkUpdated(member);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(linked.IsSuccess, linked.IsFailure ? linked.Error.Code : null);

        var version = 0u;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            version = (await members.GetByIdAsync(staged.MemberId, ct))!.Version;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        return version;
    }

    private static async Task WaitUntilBlockedAsync(IServiceProvider services, int holder, Task waiter)
    {
        var waited = Stopwatch.StartNew();
        while (!waiter.IsCompleted && waited.Elapsed < Patience)
        {
            await using var scope = services.CreateAsyncScope();
            var blocked = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.SqlQuery<int>(
                $"""SELECT count(*)::int AS "Value" FROM pg_stat_activity WHERE {holder} = ANY(pg_blocking_pids(pid))""")
                .SingleAsync(Ct);
            if (blocked > 0) return;
            await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
        }
    }

    // Una organización con su Dueña, una persona invitada todavía sin cuenta, una empresa y un rol que vale solo en ella.
    private static async Task<Staged> StageAsync(IServiceProvider provider, Owner owner)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var ownerId = Guid.Empty;
        var personId = Guid.Empty;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var users = services.GetRequiredService<IUserRepository>();
            ownerId = (await users.CreateAsync("Dueña del orden de locks", "es-AR", "America/Argentina/Buenos_Aires",
                ct)).Id;
            personId = (await users.CreateAsync("Paula Méndez", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        var tenant = Tenant.CreateBusiness("Orden de locks", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        Assert.True(tenant.SetSlug(TenantSlug.Create("orden-de-locks").Value).IsSuccess);
        var company = Company.Create(Guid.CreateVersion7(), "Norte", null, "America/Argentina/Buenos_Aires").Value;
        var invited = Member.Invite();
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ICompanyRepository>().Add(company);
            services.GetRequiredService<TenantSpaceProvisioner>().Stage(tenant,
                TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"), [ownerId], ownerId,
                company.Id);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IMemberRepository>().Add(invited);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        owner.UserId = ownerId;
        var roleId = await services.GetRequiredService<IRoleService>().CreateAsync(new CreateRoleRequest(
            "Lectura en Norte", null, RoleScope.SpecificCompany, company.Id, [Permissions.Company.Members.Read]), Ct);
        Assert.True(roleId.IsSuccess, roleId.IsFailure ? roleId.Error.Code : null);
        return new Staged(tenant.Id, company.Id, invited.Id, personId, roleId.Value);
    }

    private sealed record Staged(Guid TenantId, Guid CompanyId, Guid MemberId, Guid PersonId, Guid RoleId);

    /// <summary>Quien pide en los servicios del host de prueba: nadie hasta que se arma la organización.</summary>
    private sealed class Owner : ICurrentUser
    {
        public Guid? UserId { get; set; }
        public Domain.Users.Access? Access => Domain.Users.Access.Business;
    }

    /// <summary>Retiene al primer pedido que pasa después de armarla, y anota su sesión de la base.</summary>
    private sealed class Hold
    {
        private int _armed;

        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private TaskCompletionSource Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int ProcessId { get; private set; }

        public void Arm() => Interlocked.Exchange(ref _armed, 1);

        public void Release() => Released.TrySetResult();

        public async Task PassAsync(ApplicationDbContext context, CancellationToken cancellationToken)
        {
            if (Interlocked.Exchange(ref _armed, 0) == 0) return;
            ProcessId = await context.Database.SqlQuery<int>($"""SELECT pg_backend_pid() AS "Value" """)
                .SingleAsync(cancellationToken);
            Reached.TrySetResult();
            await Released.Task.WaitAsync(Patience, cancellationToken);
        }
    }

    private sealed class HeldMemberRepository(IMemberRepository inner, ApplicationDbContext context, Hold afterLock)
        : IMemberRepository
    {
        public async Task LockAsync(Guid memberId, CancellationToken cancellationToken)
        {
            await inner.LockAsync(memberId, cancellationToken);
            await afterLock.PassAsync(context, cancellationToken);
        }

        public Task LockUserAsync(Guid userId, CancellationToken cancellationToken) =>
            inner.LockUserAsync(userId, cancellationToken);

        public Task LockUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            inner.LockUsersAsync(userIds, cancellationToken);

        public Task<Member?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
            inner.GetByUserIdAsync(userId, cancellationToken);

        public Task<Member?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            inner.GetByIdAsync(id, cancellationToken);

        public Task<Member?> GetByIdAsync(Guid id, uint expectedVersion, CancellationToken cancellationToken) =>
            inner.GetByIdAsync(id, expectedVersion, cancellationToken);

        public void Add(Member member) => inner.Add(member);

        public void MarkUpdated(Member member) => inner.MarkUpdated(member);
    }
}
