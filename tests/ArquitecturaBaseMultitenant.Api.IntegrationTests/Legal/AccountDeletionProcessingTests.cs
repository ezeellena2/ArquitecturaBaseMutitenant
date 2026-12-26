using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Application.Services.Invitations;
using ArquitecturaBaseMultitenant.Application.Services.Legal;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using OpenIddict.EntityFrameworkCore.Models;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Legal;

/// <summary>
/// Comprueba el reclamo durable y la reanudación de una baja interrumpida. Exige terminar la limpieza y
/// anonimizar una sola vez.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AccountDeletionProcessingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Deletion_keeps_outgoing_invitations_and_anonymizes_the_inviter()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var outboundTenantId = await CreateBusinessSpaceAsync(factory.Services, account.UserId, "Invitación enviada");
        var outboundInvitationId = await IssueAsync(factory.Services, outboundTenantId, account.UserId,
            Email.Create($"external-{Guid.NewGuid():N}@example.test").Value);

        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var user = await services.GetRequiredService<ApplicationDbContext>().Users
                    .SingleAsync(row => row.Id == account.UserId, ct);
                Assert.True(user.RequestDeletion("Prueba de baja", nowUtc.AddDays(-31), 30).IsSuccess);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        await DueDeletions.RunAsync(factory.Services, Ct);

        await using var check = factory.Services.CreateAsyncScope();
        var checkedServices = check.ServiceProvider;
        var tenantScope = checkedServices.GetRequiredService<ITenantScope>();
        using (tenantScope.Enter(outboundTenantId))
        {
            var outbound = await checkedServices.GetRequiredService<IInvitationReader>().FindByIdAsync(outboundInvitationId, Ct);
            Assert.Equal(InvitationStatus.Pending, outbound!.Status);
            Assert.True(outbound.InviterDeleted);
            Assert.Null(outbound.InviterName);
        }
    }

    private static async Task<Guid> CreateBusinessSpaceAsync(IServiceProvider services, Guid userId, string name)
    {
        var tenant = Tenant.CreateBusiness(name, requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
        {
            services.GetRequiredService<TenantSpaceProvisioner>().Stage(tenant,
                TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"), [userId]);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return tenant.Id;
    }

    private static async Task<Guid> IssueAsync(IServiceProvider services, Guid tenantId, Guid inviterId, Email destination)
    {
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            services.GetRequiredService<InvitationIssuer>().IssueAsync(
                new IssueInvitationRequest(destination, inviterId, InvitationChannel.Email), ct), CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Durable_claim_resumes_partial_cleanup_and_anonymizes_pending_or_suspended_once(bool suspended)
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        await factory.Services.SeedDatabaseAsync(Ct);
        var clock = new FakeTimeProvider(factory.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        var failure = new FailOnceAfterTenant();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.AddSingleton<IAccountDeletionParticipant>(failure);
        }));
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        Guid personalId;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<ApplicationDbContext>();
            personalId = await PersonalSpaceAsync(host.Services, account.UserId);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var user = await db.Users.SingleAsync(row => row.Id == account.UserId, ct);
                if (suspended) Assert.True(user.Suspend().IsSuccess);
                Assert.True(user.RequestDeletion("Prueba de eliminación", clock.GetUtcNow().UtcDateTime, 30,
                    suspended ? Guid.CreateVersion7() : null).IsSuccess);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        clock.Advance(TimeSpan.FromDays(31));
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var first = await scope.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>().ClaimAsync(account.UserId, Ct);
            Assert.Equal(account.UserId, first.Value?.UserId);
        }
        await using (var scope = host.Services.CreateAsyncScope())
        {
            // La tiene otra copia.
            var taken = await scope.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>().ClaimAsync(account.UserId, Ct);
            Assert.Null(taken.Value);
        }

        clock.Advance(TimeSpan.FromMinutes(16));
        await DueDeletions.RunAsync(host.Services, Ct);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(suspended ? UserStatus.Suspended : UserStatus.PendingDeletion,
                (await db.Users.AsNoTracking().SingleAsync(row => row.Id == account.UserId, Ct)).Status);
            Assert.Equal(TenantStatus.Closed, (await db.Tenants.AsNoTracking().SingleAsync(row => row.Id == personalId, Ct)).Status);
            Assert.True(await db.LoginMethods.AnyAsync(row => row.UserId == account.UserId, Ct));
        }
        clock.Advance(AccountDeletionProcessor.FailureWait + TimeSpan.FromSeconds(1));
        await DueDeletions.RunAsync(host.Services, Ct);
        await DueDeletions.RunAsync(host.Services, Ct);
        await using var checkedScope = host.Services.CreateAsyncScope();
        var checkedDb = checkedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var deleted = await checkedDb.Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.Id == account.UserId, Ct);
        Assert.Equal(UserStatus.Deleted, deleted.Status);
        Assert.Null(deleted.Email);
        Assert.Null(deleted.DeletionReason);
        Assert.NotNull(deleted.DeletedAtUtc);
        Assert.Null(deleted.DeletionLeaseId);
        Assert.Null(deleted.DeletionLeaseExpiresAtUtc);
        Assert.False(await checkedDb.LoginMethods.AnyAsync(row => row.UserId == account.UserId, Ct));
        Assert.False(await checkedDb.AccountDeletionCancelTickets.AnyAsync(row => row.UserId == account.UserId, Ct));
        Assert.False(await checkedDb.LoginCodes.AnyAsync(row => row.Destination == account.Email.Value, Ct));
        Assert.False(await checkedDb.Set<OpenIddictEntityFrameworkCoreToken<Guid>>().AnyAsync(row => row.Subject == account.UserId.ToString("D"), Ct));
        Assert.False(await checkedDb.UserClaims.AnyAsync(row => row.UserId == account.UserId, Ct));
        Assert.False(await checkedDb.UserLogins.AnyAsync(row => row.UserId == account.UserId, Ct));
        Assert.False(await checkedDb.UserTokens.AnyAsync(row => row.UserId == account.UserId, Ct));
        Assert.Single(await checkedDb.SecurityEvents.Where(row => row.ActorId == account.UserId
            && row.Type == ArquitecturaBaseMultitenant.Domain.Auditing.SecurityEventType.AccountDeleted).ToArrayAsync(Ct));
        Assert.Single(await checkedDb.OutboxMessages.Where(row => row.UserId == account.UserId
            && row.Status == ArquitecturaBaseMultitenant.Domain.Messaging.OutboxStatus.Pending).ToArrayAsync(Ct));
        var acceptances = await checkedDb.LegalAcceptances.Where(row => row.UserId == account.UserId).ToArrayAsync(Ct);
        Assert.Equal(2, acceptances.Length);
        Assert.All(acceptances, row => { Assert.Null(row.IpAddress); Assert.Null(row.UserAgent); });
    }

    /// <summary>
    /// Una baja larga: cada paso lleva diez minutos, así que la reserva de quince no alcanza si nadie la renueva. En una
    /// instalación con cincuenta organizaciones entra solo a la de su membresía, a su espacio personal y al cierre, una vez cada uno.
    /// </summary>
    [Fact]
    public async Task A_long_deletion_renews_its_lease_and_enters_only_where_the_account_has_something()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        await factory.Services.SeedDatabaseAsync(Ct);
        var clock = new FakeTimeProvider(factory.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        var steps = new SlowSteps(clock, TimeSpan.FromMinutes(10));
        await using var host = Host(factory, clock, steps);
        using var client = Client(host);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var membership = await OrganizationJourney.StageAsync(factory, account, "La única con su membresía", Ct);
        await AddOrganizationsAsync(host.Services, 49);
        var personal = await PersonalSpaceAsync(host.Services, account.UserId);
        await RequestExpiredDeletionAsync(host.Services, account.UserId, clock.GetUtcNow().UtcDateTime);

        await DueDeletions.RunAsync(host.Services, Ct);

        Assert.Equal([membership, personal, null], steps.Entered);
        await using var check = host.Services.CreateAsyncScope();
        Assert.Equal(UserStatus.Deleted, (await check.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users
            .AsNoTracking().SingleAsync(row => row.Id == account.UserId, Ct)).Status);
    }

    /// <summary>
    /// Mientras una copia avanza, cada paso corre su reserva y ninguna otra toma la cuenta. Vencida, o en manos de otra copia, se
    /// rechaza sin limpiar nada.
    /// </summary>
    [Fact]
    public async Task A_lease_in_use_keeps_other_copies_out_and_an_expired_or_foreign_one_is_rejected()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        await factory.Services.SeedDatabaseAsync(Ct);
        var clock = new FakeTimeProvider(factory.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        var steps = new SlowSteps(clock, TimeSpan.Zero);
        await using var host = Host(factory, clock, steps);
        using var client = Client(host);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var membership = await OrganizationJourney.StageAsync(factory, account, "Baja que avanza", Ct);
        await RequestExpiredDeletionAsync(host.Services, account.UserId, clock.GetUtcNow().UtcDateTime);

        var first = await ClaimAsync(host.Services, account.UserId);
        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.True((await ProcessAsync(first!)).IsSuccess);
        clock.Advance(TimeSpan.FromMinutes(6));
        // Ya pasó el plazo del reclamo, no el de la reserva renovada.
        Assert.Null(await ClaimAsync(host.Services, account.UserId));

        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(AccountDeletionErrors.LeaseInvalid, (await PlanAsync(first!)).Error);
        Assert.Equal(AccountDeletionErrors.LeaseInvalid, (await ProcessAsync(first!)).Error);
        var second = await ClaimAsync(host.Services, account.UserId);
        Assert.Equal(account.UserId, second!.UserId);
        Assert.Equal(AccountDeletionErrors.LeaseInvalid, (await PlanAsync(first!)).Error);
        Assert.Equal(AccountDeletionErrors.LeaseInvalid, (await ProcessAsync(first!)).Error);
        Assert.True((await ProcessAsync(second)).IsSuccess);
        Assert.Equal([membership, membership], steps.Entered);

        Task<Result<AccountDeletionWork>> PlanAsync(AccountDeletionWork work) => InScopeAsync(host.Services, service =>
            service.PlanAsync(new AccountDeletionClaim(work.UserId, work.LeaseId), Ct));
        Task<Result> ProcessAsync(AccountDeletionWork work) => InScopeAsync(host.Services, service =>
            service.ProcessTenantAsync(work, work.Tenants.Single(row => row.TenantId == membership), Ct));
    }

    /// <summary>
    /// Lo que cubre el plan sin que la cuenta sea miembro hoy: donde lo fue, donde la invitaron a un destino suyo y lo que declara un
    /// participante. Una organización sin nada suyo queda afuera, y el espacio personal de otra persona también, aunque lo declaren.
    /// </summary>
    [Fact]
    public async Task The_plan_covers_past_memberships_invitations_and_declared_organizations_but_never_another_personal_space()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        await factory.Services.SeedDatabaseAsync(Ct);
        var clock = new FakeTimeProvider(factory.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        var steps = new SlowSteps(clock, TimeSpan.Zero);
        await using var host = Host(factory, clock, steps);
        using var client = Client(host);
        using var ownerClient = Client(host);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var owner = await AccountJourney.RegisterAsync(factory, ownerClient, Ct);
        var left = await OrganizationJourney.StageAsync(factory, owner, "Donde trabajó", Ct);
        var inviting = await OrganizationJourney.StageAsync(factory, owner, "La invitó", Ct);
        var declared = await OrganizationJourney.StageAsync(factory, owner, "Tiene un dato suyo", Ct);
        await OrganizationJourney.StageAsync(factory, owner, "Sin nada suyo", Ct);
        await RemoveMemberAsync(factory.Services, left, await OrganizationJourney.AddActiveMemberAsync(factory, left, account.UserId, Ct));
        var invitationId = await IssueAsync(factory.Services, inviting, owner.UserId, account.Email);
        var personal = await PersonalSpaceAsync(host.Services, account.UserId);
        steps.Declared = [declared, await PersonalSpaceAsync(host.Services, owner.UserId)];
        await RequestExpiredDeletionAsync(host.Services, account.UserId, clock.GetUtcNow().UtcDateTime);

        await DueDeletions.RunAsync(host.Services, Ct);

        Guid?[] expected = [.. new[] { left, inviting, declared }.Order().Select(id => (Guid?)id), personal, null];
        Assert.Equal(expected, steps.Entered);
        await using var check = host.Services.CreateAsyncScope();
        using var tenant = check.ServiceProvider.GetRequiredService<ITenantScope>().Enter(inviting);
        Assert.Equal(InvitationStatus.Revoked,
            (await check.ServiceProvider.GetRequiredService<IInvitationReader>().FindByIdAsync(invitationId, Ct))!.Status);
    }

    /// <summary>
    /// Quien invita mira la reserva con el bloqueo de la cuenta y confirma después. Si la baja toma la cuenta en el medio, el plan
    /// espera a esa invitación y entra a su organización: si no, quedaría pendiente y atada a una cuenta borrada.
    /// </summary>
    [Fact]
    public async Task The_plan_waits_for_an_invitation_in_progress_and_the_deletion_revokes_it()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        await factory.Services.SeedDatabaseAsync(Ct);
        var hold = new CommitHold(context => context.ChangeTracker.Entries<Invitation>().Any());
        await using var host = factory.WithWebHostBuilder(hold.Install);
        using var client = Client(host);
        using var ownerClient = Client(host);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var owner = await AccountJourney.RegisterAsync(factory, ownerClient, Ct);
        var inviting = await OrganizationJourney.StageAsync(factory, owner, "La está invitando", Ct);
        await RequestExpiredDeletionAsync(host.Services, account.UserId, host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        AccountDeletionClaim? claim = null;
        var invitationId = Guid.Empty;

        var (invited, planned) = await hold.RaceAsync(host.Services, InviteAsync, PlanAsync, Ct);

        Assert.Null(await invited);
        var work = (await planned)!;
        Assert.Contains(work.Tenants, tenant => tenant.TenantId == inviting);
        Assert.True(hold.SecondWaited, "El plan no esperó a la invitación en curso.");
        foreach (var tenant in work.Tenants)
            Assert.True((await InScopeAsync(host.Services, service => service.ProcessTenantAsync(work, tenant, Ct))).IsSuccess);
        Assert.True((await InScopeAsync(host.Services, service => service.CompleteAsync(work, Ct))).IsSuccess);
        await using var check = host.Services.CreateAsyncScope();
        using var organization = check.ServiceProvider.GetRequiredService<ITenantScope>().Enter(inviting);
        var row = await check.ServiceProvider.GetRequiredService<IInvitationReader>().FindByIdAsync(invitationId, Ct);
        Assert.Equal((InvitationStatus.Revoked, MemberStatus.Removed), (row!.Status, row.MemberStatus));

        async Task<AccountDeletionWork?> InviteAsync()
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(inviting);
            var issued = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var result = await scope.ServiceProvider.GetRequiredService<InvitationIssuer>().IssueAsync(
                    new IssueInvitationRequest(account.Email, owner.UserId, InvitationChannel.Email), ct);
                // Ya vio que la baja no empezó y todavía no escribió nada en la base.
                claim = (await InScopeAsync(host.Services, service => service.ClaimAsync(account.UserId, ct))).Value;
                return result;
            }, CommitPolicy.OnSuccess, Ct);
            Assert.Equal(account.UserId, claim?.UserId);
            invitationId = issued.Value;
            return null;
        }

        async Task<AccountDeletionWork?> PlanAsync() =>
            (await InScopeAsync(host.Services, service => service.PlanAsync(claim!, Ct))).Value;
    }

    /// <summary>Una cuenta que falla queda tomada hasta su próximo intento, y la que sigue se borra igual.</summary>
    [Fact]
    public async Task An_account_that_cannot_be_planned_does_not_stop_the_next_one()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        await factory.Services.SeedDatabaseAsync(Ct);
        var clock = new FakeTimeProvider(factory.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        var steps = new SlowSteps(clock, TimeSpan.Zero);
        await using var host = Host(factory, clock, steps);
        using var firstClient = Client(host);
        using var secondClient = Client(host);
        var broken = await AccountJourney.RegisterAsync(factory, firstClient, Ct);
        var next = await AccountJourney.RegisterAsync(factory, secondClient, Ct);
        steps.BrokenUserId = broken.UserId;
        await RequestExpiredDeletionAsync(host.Services, broken.UserId, clock.GetUtcNow().UtcDateTime.AddDays(-1));
        await RequestExpiredDeletionAsync(host.Services, next.UserId, clock.GetUtcNow().UtcDateTime);

        await DueDeletions.RunAsync(host.Services, Ct);

        Assert.Equal(1, steps.BrokenPlans);
        Assert.Equal((UserStatus.PendingDeletion, UserStatus.Deleted), (await StatusAsync(broken.UserId), await StatusAsync(next.UserId)));
        steps.BrokenUserId = null;
        clock.Advance(AccountDeletionProcessor.FailureWait + TimeSpan.FromSeconds(1));
        await DueDeletions.RunAsync(host.Services, Ct);
        Assert.Equal(UserStatus.Deleted, await StatusAsync(broken.UserId));

        async Task<UserStatus> StatusAsync(Guid userId)
        {
            await using var scope = host.Services.CreateAsyncScope();
            return (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users
                .AsNoTracking().SingleAsync(row => row.Id == userId, Ct)).Status;
        }
    }

    /// <summary>
    /// Una baja que falla siempre. Su aviso puede llegar repetido, y cada arranque y cada corte de RabbitMQ dejan otro: igual hay un solo
    /// intento por hora, y los que sobran terminan sin dejar nada.
    /// </summary>
    [Fact]
    public async Task A_deletion_that_keeps_failing_is_tried_once_an_hour_however_many_notices_arrive()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        await factory.Services.SeedDatabaseAsync(Ct);
        var clock = new FakeTimeProvider(factory.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        var steps = new SlowSteps(clock, TimeSpan.Zero);
        await using var host = Host(factory, clock, steps);
        using var client = Client(host);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        steps.BrokenUserId = account.UserId;
        await RequestExpiredDeletionAsync(host.Services, account.UserId, clock.GetUtcNow().UtcDateTime);
        var first = new ProcessAccountDeletion(AccountDeletionStage.Account, account.UserId, clock.GetUtcNow().UtcDateTime);

        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => DeliverAsync(first)));
        Assert.Equal(1, steps.BrokenPlans);
        for (var hour = 1; hour <= 2; hour++)
        {
            // Dos arranques más, y vuelve a llegar todo lo que quedó guardado para esta hora.
            for (var start = 0; start < 2; start++)
                await ActivatorUtilities.CreateInstance<AccountDeletionSafetyNetParticipant>(host.Services).RunAsync(startedAtUtc: null, Ct);
            var before = clock.GetUtcNow().UtcDateTime;
            clock.Advance(AccountDeletionProcessor.FailureWait + TimeSpan.FromSeconds(1));
            foreach (var notice in await NoticesAsync(before)) await DeliverAsync(notice);

            Assert.Equal(1 + hour, steps.BrokenPlans);
            // El aviso que cuida la reserva mientras corre y el del próximo intento. Si otro tenía tomada la cuenta en ese momento, hay además
            // uno para enseguida, que no se cuenta.
            Assert.Equal(2, (await NoticesAsync(clock.GetUtcNow().UtcDateTime.AddMinutes(1))).Count);
        }

        async Task DeliverAsync(ProcessAccountDeletion notice) =>
            Assert.True((await DueDeletions.ConsumeAsync(host.Services, notice, Ct)).IsSuccess);

        async Task<IReadOnlyList<ProcessAccountDeletion>> NoticesAsync(DateTime afterUtc) =>
            [.. (await ScheduledNotices.ListAsync<ProcessAccountDeletion>(factory, "identity.process-account-deletion",
                notice => notice.SubjectId == account.UserId && notice.DueUtc > afterUtc, Ct)).Select(row => row.Message)];
    }

    private static async Task RemoveMemberAsync(IServiceProvider services, Guid tenantId, Guid memberId)
    {
        await using var scope = services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var member = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Members.SingleAsync(row => row.Id == memberId, ct);
            Assert.True(member.Remove().IsSuccess);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task<AccountDeletionWork?> ClaimAsync(IServiceProvider services, Guid userId)
    {
        var claimed = await InScopeAsync(services, service => service.ClaimAsync(userId, Ct));
        Assert.True(claimed.IsSuccess);
        if (claimed.Value is not { } claim) return null;
        var planned = await InScopeAsync(services, service => service.PlanAsync(claim, Ct));
        Assert.True(planned.IsSuccess);
        return planned.Value;
    }

    private static async Task<T> InScopeAsync<T>(IServiceProvider services, Func<IAccountDeletionProcessingService, Task<T>> step)
    {
        await using var scope = services.CreateAsyncScope();
        return await step(scope.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>());
    }

    private static WebApplicationFactory<Program> Host(ApiFactory factory, FakeTimeProvider clock, IAccountDeletionParticipant participant) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.AddSingleton(participant);
        }));

    private static HttpClient Client(WebApplicationFactory<Program> host) => host.CreateClient(new WebApplicationFactoryClientOptions
    { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task AddOrganizationsAsync(IServiceProvider services, int count)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            for (var index = 0; index < count; index++)
            {
                var organization = Tenant.CreateBusiness($"Organización ajena {index:D2}", requiresApproval: false);
                Assert.True(organization.Activate().IsSuccess);
                scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Tenants.Add(organization);
            }

            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task<Guid> PersonalSpaceAsync(IServiceProvider services, Guid userId)
    {
        await using var scope = services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IUserTenantAccessReader>().ListForUserAsync(userId, Ct))
            .Single(access => access.Kind == TenantKind.Personal).TenantId;
    }

    private static async Task RequestExpiredDeletionAsync(IServiceProvider services, Guid userId, DateTime nowUtc)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var user = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.SingleAsync(row => row.Id == userId, ct);
            Assert.True(user.RequestDeletion("Prueba de baja", nowUtc.AddDays(-31), 30).IsSuccess);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private sealed class SlowSteps(FakeTimeProvider clock, TimeSpan duration) : IAccountDeletionParticipant
    {
        internal List<Guid?> Entered { get; } = [];
        internal IReadOnlyList<Guid> Declared { get; set; } = [];
        internal Guid? BrokenUserId { get; set; }
        internal int BrokenPlans { get; private set; }
        public Task<IReadOnlyList<Error>> CheckAsync(AccountDeletionContext context, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Error>>([]);
        public Task OnRequestedAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;
        public Task OnCancelledAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;
        public Task ExecuteAsync(AccountDeletionContext context, CancellationToken ct)
        {
            Entered.Add(context.TenantId);
            clock.Advance(duration);
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<Guid>> ListOrganizationsAsync(Guid userId, CancellationToken ct)
        {
            if (userId != BrokenUserId) return Task.FromResult(Declared);
            BrokenPlans++;
            throw new InvalidOperationException("Simulated plan failure.");
        }
    }

    private sealed class FailOnceAfterTenant : IAccountDeletionParticipant
    {
        private bool failed;
        public Task<IReadOnlyList<Error>> CheckAsync(AccountDeletionContext context, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Error>>([]);
        public Task OnRequestedAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;
        public Task OnCancelledAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;
        public Task ExecuteAsync(AccountDeletionContext context, CancellationToken ct)
        {
            if (context.TenantId is null && !failed)
            {
                failed = true;
                throw new InvalidOperationException("Simulated participant failure.");
            }
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<Guid>> ListOrganizationsAsync(Guid userId, CancellationToken ct) => Task.FromResult<IReadOnlyList<Guid>>([]);
    }
}
