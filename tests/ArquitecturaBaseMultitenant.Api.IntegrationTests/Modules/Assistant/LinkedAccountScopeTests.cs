using System.Data;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>La escritura de una cuenta vinculada abre su propia unidad de trabajo tras releer su acceso de organización.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class LinkedAccountScopeTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_consumer_runs_with_the_linked_actor_and_writes_only_in_its_organization()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var first = await OrganizationJourney.StageAsync(factory, account, "Taller", Ct);
        var other = await OrganizationJourney.StageAsync(factory, account, "Taller", Ct);
        using var parent = factory.Services.CreateScope();
        var services = parent.ServiceProvider;
        var scope = services.GetRequiredService<ILinkedAccountScope>();
        var outer = services.GetRequiredService<ApplicationDbContext>();
        var name = "Prueba " + Guid.NewGuid().ToString("N");
        var request = new IdempotentRequest(Guid.NewGuid(), "digest", "fixture:role");
        IExecutionActorContext? captured = null;
        using (services.GetRequiredService<ITenantScope>().Enter(first))
        {
            var saved = await scope.RunForLinkedAccountAsync<IServiceProvider, Guid>(account.UserId, async (inner, token) =>
            {
                var db = inner.GetRequiredService<ApplicationDbContext>();
                Assert.NotSame(outer, db);
                Assert.Null(db.Database.CurrentTransaction);
                Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
                captured = inner.GetRequiredService<IExecutionActorContext>();
                var actor = captured.Actor;
                Assert.NotNull(actor);
                Assert.Equal(CapabilityChannel.WhatsApp, actor.Channel);
                Assert.Equal(Access.Business, actor.Access);
                Assert.Equal(TenantKind.Business, actor.TenantKind);
                Assert.Equal(account.UserId, inner.GetRequiredService<ICurrentUser>().UserId);
                Assert.Equal(first, inner.GetRequiredService<ITenantContext>().RequiredTenantId);
                Assert.Null(services.GetRequiredService<ICurrentUser>().UserId);
                var consumer = inner.GetRequiredService<IIdempotentRequestScope>();
                using var entered = consumer.Enter(request);
                var writer = inner.GetRequiredService<IIdempotentRequestContext>();
                Assert.Same(request, writer.Request);
                Assert.Null(services.GetRequiredService<IIdempotentRequestContext>().Request);
                var role = Role.Create(name, null, RoleScope.Organization, null, [Permissions.Users.Read]).Value;
                var result = await inner.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
                {
                    inner.GetRequiredService<IRoleRepository>().Add(role);
                    return Task.FromResult(Result.Success(role.Id));
                }, CommitPolicy.OnSuccess, token);
                Assert.True(result.IsSuccess);
                writer.CommitBinding("fixture", role.Id);
                Assert.Equal(("fixture", role.Id), consumer.CommittedBinding);
                return result;
            }, Ct);
            Assert.True(saved.IsSuccess);
            Assert.NotNull(captured);
            Assert.Null(captured.Actor);
            Assert.Null(services.GetRequiredService<ICurrentUser>().UserId);
            Assert.True(await outer.Roles.AsNoTracking().AnyAsync(row => row.Id == saved.Value && row.Name == name, Ct));
        }
        using var check = factory.Services.CreateScope();
        using var tenant = check.ServiceProvider.GetRequiredService<ITenantScope>().Enter(other);
        Assert.False(await check.ServiceProvider.GetRequiredService<ApplicationDbContext>().Roles.AnyAsync(row => row.Name == name, Ct));
    }

    [Theory]
    [InlineData("account")]
    [InlineData("membership")]
    [InlineData("organization")]
    public async Task Each_attempt_rechecks_the_account_and_membership_before_resolving_the_writer(string change)
    {
        using var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Revalidación", Ct);
        using var parent = factory.Services.CreateScope();
        var services = parent.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var scope = services.GetRequiredService<ILinkedAccountScope>();
        var first = await scope.RunForLinkedAccountAsync<ICurrentUser, bool>(owner.UserId,
            (user, _) => Task.FromResult(Result.Success(user.UserId == owner.UserId)), Ct);
        Assert.True(first.Value);
        using var mutation = factory.Services.CreateScope();
        var provider = mutation.ServiceProvider;
        provider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var changed = await provider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var db = provider.GetRequiredService<ApplicationDbContext>();
            if (change == "account") return await provider.GetRequiredService<IUserRepository>().SuspendAsync(owner.UserId, token);
            if (change == "organization") return (await db.Tenants.SingleAsync(row => row.Id == tenantId, token)).Suspend();
            return (await db.Members.SingleAsync(row => row.UserId == owner.UserId, token)).Remove();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(changed.IsSuccess);
        Assert.True((await DeniedAsync(scope, owner.UserId)).IsFailure);
    }

    [Fact]
    public async Task A_different_organization_a_personal_space_or_no_binding_cannot_supply_the_actor()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        using var otherClient = AssistantTestData.Client(factory);
        var other = await AccountJourney.RegisterAsync(factory, otherClient, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, other, "Organización ajena", Ct);
        using var parent = factory.Services.CreateScope();
        var services = parent.ServiceProvider;
        var scope = services.GetRequiredService<ILinkedAccountScope>();
        var tenants = services.GetRequiredService<ITenantScope>();
        Assert.True((await DeniedAsync(scope, account.UserId)).IsFailure);
        using (tenants.Enter(tenantId, TenantKind.Personal))
            Assert.True((await DeniedAsync(scope, other.UserId)).IsFailure);
        using (tenants.Enter(tenantId))
        {
            Assert.True((await DeniedAsync(scope, Guid.Empty)).IsFailure);
            Assert.True((await DeniedAsync(scope, account.UserId)).IsFailure);
        }
    }

    [Fact]
    public async Task The_consumer_cannot_escape_an_open_transaction_an_existing_actor_or_an_http_request()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, account, "Límites", Ct);
        using var parent = factory.Services.CreateScope();
        var services = parent.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var scope = services.GetRequiredService<ILinkedAccountScope>();
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async _ =>
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => ForbiddenEntryAsync(scope, account.UserId));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        var db = services.GetRequiredService<ApplicationDbContext>();
        await db.Database.OpenConnectionAsync(Ct);
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => ForbiddenEntryAsync(scope, account.UserId));
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
        var access = services.GetRequiredService<IHttpContextAccessor>();
        var original = access.HttpContext;
        try
        {
            access.HttpContext = new DefaultHttpContext();
            await Assert.ThrowsAsync<InvalidOperationException>(() => ForbiddenEntryAsync(scope, account.UserId));
        }
        finally
        {
            access.HttpContext = original;
        }
        var nested = await scope.RunForLinkedAccountAsync<ILinkedAccountScope, bool>(account.UserId, async (inner, _) =>
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => ForbiddenEntryAsync(inner, account.UserId));
            return true;
        }, Ct);
        Assert.True(nested.Value);
    }

    [Fact]
    public async Task A_failed_attempt_does_not_leave_the_actor_or_the_key_in_a_later_attempt()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, account, "Reintentos", Ct);
        using var parent = factory.Services.CreateScope();
        var services = parent.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var scope = services.GetRequiredService<ILinkedAccountScope>();
        IExecutionActorContext? previous = null;
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            scope.RunForLinkedAccountAsync<IServiceProvider, bool>(account.UserId, async (inner, _) =>
            {
                previous = inner.GetRequiredService<IExecutionActorContext>();
                using var attempt = inner.GetRequiredService<IIdempotentRequestScope>()
                    .Enter(new IdempotentRequest(Guid.NewGuid(), "digest", "fixture:cancel"));
                await Task.Yield();
                Assert.Equal(account.UserId, previous.Actor?.OwnerUserId);
                throw new OperationCanceledException();
            }, Ct));
        Assert.NotNull(previous);
        Assert.Null(previous.Actor);
        Assert.Null(services.GetRequiredService<IExecutionActorContext>().Actor);
        var retry = await scope.RunForLinkedAccountAsync<IIdempotentRequestContext, bool>(account.UserId,
            (binding, _) => Task.FromResult(Result.Success(binding.Request is null)), Ct);
        Assert.True(retry.Value);
    }

    private static Task<Result<bool>> DeniedAsync(ILinkedAccountScope scope, Guid userId) =>
        scope.RunForLinkedAccountAsync<UnregisteredWriter, bool>(userId, (_, _) => throw new InvalidOperationException("Unexpected write."), Ct);

    private static Task<Result<bool>> ForbiddenEntryAsync(ILinkedAccountScope scope, Guid userId) =>
        scope.RunForLinkedAccountAsync<ICurrentUser, bool>(userId, (_, _) => Task.FromResult(Result.Success(true)), Ct);

    private sealed class UnregisteredWriter;
}
