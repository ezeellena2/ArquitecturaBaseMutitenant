using System.Collections.Concurrent;
using System.Data.Common;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// ADR 0077 §2 (KAN-456): los cinco trabajos recurrentes multi-alcance descubren en una sola función <c>SECURITY DEFINER</c>
/// (<c>SETOF uuid</c>) qué alcances tienen filas vencidas y llaman <see cref="TenantJobRunner.RunAsync"/> únicamente sobre esos:
/// con 50 alcances vacíos hacen cero entradas a <c>app.tenant_id</c>, y con un alcance vencido entran exclusivamente a ese.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class ScheduledJobRetentionDiscoveryTests
{
    private static readonly DateTimeOffset Now = new(2047, 4, 15, 12, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    static partial void ConfigureModuleFakes(IServiceCollection services);

    static partial void AssertAssistantDiscovery(
        WebApplicationFactory<Program> host,
        TenantEntrySqlProbe probe,
        Guid ownerUserId,
        IReadOnlyList<Guid> businessTenants,
        IReadOnlyList<Guid> personalTenants,
        DateTime nowUtc,
        List<Func<Task>> checks);

    static partial void AssertWhatsAppDiscovery(
        WebApplicationFactory<Program> host,
        TenantEntrySqlProbe probe,
        Guid ownerUserId,
        IReadOnlyList<Guid> businessTenants,
        DateTime nowUtc,
        List<Func<Task>> checks);

    [Fact]
    public async Task Fifty_empty_scopes_do_zero_entries_and_one_due_scope_per_job_enters_only_that_scope()
    {
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();

        var clock = new FakeTimeProvider(Now);
        var probe = new TenantEntrySqlProbe();

        await using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            foreach (var hosted in services.Where(descriptor =>
                descriptor.ServiceType == typeof(IHostedService)
                && descriptor.ImplementationType?.FullName?.StartsWith("Hangfire.", StringComparison.Ordinal) == true).ToArray())
            {
                services.Remove(hosted);
            }

            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
            // Los avisos que se dejan no se consumen solos: la prueba mira por separado quién descubre y quién registra.
            services.Replace(ServiceDescriptor.Singleton<IMessageQueue, SilentQueue>());
            ConfigureModuleFakes(services);
            Probe(services, probe);
        }));

        using var _ = host.CreateClient();
        var nowUtc = clock.GetUtcNow().UtcDateTime;

        var (ownerUserId, businessTenants, personalTenants) = await SeedFiftyBusinessAndFifteenPersonalScopesAsync(host.Services);

        // En una organización sembramos una única invitación cerrada antigua (la última de ese miembro/destino, que ADR 0062 conserva):
        // tampoco debe provocar una entrada inútil en InvitationRetentionJob.
        await SeedSinglePreservedClosedInvitationAsync(host.Services, businessTenants[16], ownerUserId, nowUtc);

        // 1) Con 50 organizaciones y 15 espacios personales sin filas elegibles: 0 entradas a alcances al recuperar vencimientos y en InvitationRetentionJob.
        probe.Arm();
        await RecoverExpiriesAsync(host.Services);
        var expiryIdle = probe.Disarm();
        Assert.Empty(expiryIdle.EnteredTenants);
        Assert.Contains(
            expiryIdle.Commands,
            sql => sql.Contains("list_organizations_with_unrecorded_invitation_expiries", StringComparison.Ordinal));

        probe.Arm();
        await RunJobAsync<InvitationRetentionJob>(host);
        var retentionIdle = probe.Disarm();
        Assert.Empty(retentionIdle.EnteredTenants);
        Assert.Contains(
            retentionIdle.Commands,
            sql => sql.Contains("list_organizations_with_expired_closed_invitations", StringComparison.Ordinal));

        // 2) Una sola organización con invitación pendiente vencida y una sola con invitación cerrada elegible: entra solo a esa.
        var dueExpiryTenant = businessTenants[5];
        var expiredInvitationId = await SeedDuePendingInvitationAsync(host.Services, dueExpiryTenant, ownerUserId, nowUtc);

        probe.Arm();
        await RecoverExpiriesAsync(host.Services);
        Assert.Equal([dueExpiryTenant], probe.Disarm().EnteredTenants);
        probe.Arm();
        await DueInvitations.RecordAsync(host.Services, Ct);
        // La tanda vino incompleta: no hay una segunda vuelta que solo confirme que no queda nada.
        Assert.Single(probe.Disarm().Commands, IsExpiryListing);
        Assert.NotNull(await ReadInvitationExpiryRecordedAtAsync(host.Services, dueExpiryTenant, expiredInvitationId));

        // El vencimiento se registra también en una organización cerrada (trabajo 4), y sigue entrando solo a la que lo tiene.
        var closedTenant = businessTenants[7];
        var expiredInClosedId = await SeedDuePendingInvitationAsync(host.Services, closedTenant, ownerUserId, nowUtc);
        await CloseAsync(host.Services, closedTenant);

        probe.Arm();
        await RecoverExpiriesAsync(host.Services);
        Assert.Equal([closedTenant], probe.Disarm().EnteredTenants);
        await DueInvitations.RecordAsync(host.Services, Ct);
        Assert.NotNull(await ReadInvitationExpiryRecordedAtAsync(host.Services, closedTenant, expiredInClosedId));

        var dueRetentionTenant = businessTenants[15];
        var (olderClosedId, newerClosedId) = await SeedPurgeableAndLatestClosedInvitationsAsync(
            host.Services, dueRetentionTenant, ownerUserId, nowUtc);

        probe.Arm();
        await RunJobAsync<InvitationRetentionJob>(host);
        var retentionSingle = probe.Disarm();
        Assert.Equal([dueRetentionTenant], retentionSingle.EnteredTenants);
        Assert.False(await InvitationExistsAsync(host.Services, dueRetentionTenant, olderClosedId));
        Assert.True(await InvitationExistsAsync(host.Services, dueRetentionTenant, newerClosedId));

        // La que venció sin aceptarse se purga a los 30 días de vencida (trabajo 5): hace entrar a su organización. La del Dueño que
        // Plataforma invitó no, mientras la organización siga abierta, ni la que todavía no está en la auditoría.
        var expiredTenant = businessTenants[18];
        var expiredLongAgoId = await SeedDuePendingInvitationAsync(host.Services, expiredTenant, ownerUserId, nowUtc.AddDays(-30));
        var pendingOwnerTenant = businessTenants[19];
        var pendingOwnerId = await SeedDuePendingInvitationAsync(host.Services, pendingOwnerTenant, ownerUserId, nowUtc.AddDays(-30));
        await AddPendingOwnerAsync(host.Services, pendingOwnerTenant, pendingOwnerId);
        await DueInvitations.RecordAsync(host.Services, Ct);
        var unrecordedTenant = businessTenants[20];
        var unrecordedId = await SeedDuePendingInvitationAsync(host.Services, unrecordedTenant, ownerUserId, nowUtc.AddDays(-30));

        probe.Arm();
        await RunJobAsync<InvitationRetentionJob>(host);
        var expiredPurge = probe.Disarm();
        Assert.Equal([expiredTenant], expiredPurge.EnteredTenants);
        Assert.False(await InvitationExistsAsync(host.Services, expiredTenant, expiredLongAgoId));
        Assert.True(await InvitationExistsAsync(host.Services, pendingOwnerTenant, pendingOwnerId));
        Assert.True(await InvitationExistsAsync(host.Services, unrecordedTenant, unrecordedId));

        var moduleChecks = new List<Func<Task>>();
        AssertAssistantDiscovery(host, probe, ownerUserId, businessTenants, personalTenants, nowUtc, moduleChecks);
        AssertWhatsAppDiscovery(host, probe, ownerUserId, businessTenants, nowUtc, moduleChecks);
        foreach (var check in moduleChecks)
        {
            await check();
        }
    }

    /// <summary>
    /// KAN-682: la misma regla para todo el catálogo, también para el trabajo que se agregue mañana (su red de seguridad corre
    /// como uno más): con organizaciones sin nada pendiente, ninguno entra a ninguna.
    /// </summary>
    [Fact]
    public async Task With_nothing_pending_no_scheduled_job_enters_an_organization()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var probe = new TenantEntrySqlProbe();
        await using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            foreach (var hosted in services.Where(descriptor =>
                descriptor.ServiceType == typeof(IHostedService)
                && descriptor.ImplementationType?.FullName?.StartsWith("Hangfire.", StringComparison.Ordinal) == true).ToArray())
            {
                services.Remove(hosted);
            }

            ConfigureModuleFakes(services);
            Probe(services, probe);
        }));
        using var _ = host.CreateClient();
        var (_, businesses, _) = await SeedFiftyBusinessAndFifteenPersonalScopesAsync(host.Services);
        // Control positivo: la sonda ve una entrada a una organización vacía aunque no abra ninguna transacción.
        probe.Arm();
        await using (var scope = host.Services.CreateAsyncScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(businesses[0]);
            Assert.False(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Members.AnyAsync(Ct));
        }

        Assert.Equal([businesses[0]], probe.Disarm().EnteredTenants);
        var jobs = host.Services.GetRequiredService<ScheduledJobCatalog>().All;
        Assert.NotEmpty(jobs);

        var entered = new List<string>();
        foreach (var job in jobs.OrderBy(job => job.Id, StringComparer.Ordinal))
        {
            probe.Arm();
            await using (var scope = host.Services.CreateAsyncScope())
                await ((IScheduledJob)scope.ServiceProvider.GetRequiredService(job.JobType)).RunAsync(Ct);
            var snapshot = probe.Disarm();
            if (snapshot.EnteredTenants.Length > 0) entered.Add($"{job.Id}: {snapshot.EnteredTenants.Length}");
        }

        Assert.Empty(entered);
    }

    /// <summary>
    /// Un trabajo entra a una organización pidiendo el alcance, y la base lo ve recién al fijar el tenant en una transacción:
    /// la sonda mira las dos cosas, así una entrada que solo lee no le pasa por al lado.
    /// </summary>
    private static void Probe(IServiceCollection services, TenantEntrySqlProbe probe)
    {
        services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(probe));
        var real = services.Last(descriptor => descriptor.ServiceType == typeof(ITenantScope));
        services.Remove(real);
        services.Add(new ServiceDescriptor(typeof(ITenantScope),
            provider => new RecordingTenantScope((ITenantScope)real.ImplementationFactory!(provider), probe), real.Lifetime));
    }

    private sealed class RecordingTenantScope(ITenantScope inner, TenantEntrySqlProbe probe) : ITenantScope
    {
        public IDisposable Enter(Guid tenantId)
        {
            probe.Entered(tenantId);
            return inner.Enter(tenantId);
        }

        public IDisposable Enter(Guid tenantId, TenantKind kind)
        {
            probe.Entered(tenantId);
            return inner.Enter(tenantId, kind);
        }
    }

    /// <summary>La lista de una tanda del vencimiento: va por fecha y con tope.</summary>
    private static bool IsExpiryListing(string sql) => sql.Contains("\"ExpiryRecordedAtUtc\" IS NULL", StringComparison.Ordinal)
        && sql.Contains("\"ExpiresAtUtc\"", StringComparison.Ordinal) && sql.Contains("LIMIT", StringComparison.Ordinal);

    /// <summary>Lo que hace cada copia al arrancar con los vencimientos: descubre qué organizaciones tienen alguno y les vuelve a dejar el aviso.</summary>
    private static async Task RecoverExpiriesAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await Assert.Single(scope.ServiceProvider.GetServices<IBackgroundSafetyNetParticipant>().OfType<InvitationExpirySafetyNetParticipant>())
            .RunAsync(startedAtUtc: null, Ct);
    }

    private static async Task CloseAsync(IServiceProvider services, Guid tenantId)
    {
        await using var scope = services.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var closed = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var tenant = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().GetByIdAsync(tenantId, ct))!;
            Assert.True(tenant.Suspend().IsSuccess);
            return tenant.Close();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(closed.IsSuccess);
    }

    private static async Task AddPendingOwnerAsync(IServiceProvider services, Guid tenantId, Guid invitationId)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(__ =>
        {
            scope.ServiceProvider.GetRequiredService<IPendingTenantOwnerRepository>()
                .Add(tenantId, invitationId, Email.Create("dueno-pendiente@example.test").Value);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    internal static async Task RunJobAsync<TJob>(WebApplicationFactory<Program> host) where TJob : IScheduledJob
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TJob>().RunAsync(Ct);
    }

    private static async Task<(Guid OwnerUserId, Guid[] BusinessTenants, Guid[] PersonalTenants)>
        SeedFiftyBusinessAndFifteenPersonalScopesAsync(IServiceProvider services)
    {
        Guid ownerUserId = Guid.Empty;
        var businesses = new Guid[50];
        var personals = new Guid[15];

        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var user = await scope.ServiceProvider.GetRequiredService<IUserRepository>()
                    .CreateAsync("Dueña Descubrimiento", "es-AR", "America/Argentina/Buenos_Aires", ct);
                ownerUserId = user.Id;

                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                for (var i = 0; i < businesses.Length; i++)
                {
                    var business = Tenant.CreateBusiness($"Org Descubrimiento {i:D2}", requiresApproval: false);
                    Assert.True(business.Activate().IsSuccess);
                    businesses[i] = business.Id;
                    db.Tenants.Add(business);
                }

                for (var i = 0; i < personals.Length; i++)
                {
                    var personal = Tenant.CreatePersonal($"Personal Descubrimiento {i:D2}");
                    personals[i] = personal.Id;
                    db.Tenants.Add(personal);
                }

                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        return (ownerUserId, businesses, personals);
    }

    private static async Task<Guid> SeedDuePendingInvitationAsync(
        IServiceProvider services, Guid tenantId, Guid inviterUserId, DateTime nowUtc)
    {
        Guid invitationId = Guid.Empty;
        await using var scope = services.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(__ =>
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var member = Member.Invite(inviterUserId);
            var destination = InvitationIdentity.ForEmail(
                Email.Create($"vencida-{Guid.NewGuid():N}@example.test").Value);
            var invitation = Invitation.Issue(
                member.Id,
                inviterUserId,
                destination,
                "email",
                $"hash-{Guid.NewGuid():N}",
                nowUtc.AddDays(-8),
                TimeSpan.FromDays(7));
            invitationId = invitation.Id;
            db.AddRange(member, invitation);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return invitationId;
    }

    private static async Task SeedSinglePreservedClosedInvitationAsync(
        IServiceProvider services, Guid tenantId, Guid inviterUserId, DateTime nowUtc)
    {
        await using var scope = services.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(__ =>
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var member = Member.Invite(inviterUserId);
            var destination = InvitationIdentity.ForEmail(
                Email.Create($"unica-{Guid.NewGuid():N}@example.test").Value);
            var only = Invitation.Issue(
                member.Id,
                inviterUserId,
                destination,
                "email",
                $"hash-only-{Guid.NewGuid():N}",
                nowUtc.AddDays(-60),
                TimeSpan.FromDays(7));
            Assert.True(only.Revoke(nowUtc.AddDays(-59)).IsSuccess);
            db.AddRange(member, only);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task<(Guid OlderId, Guid NewerId)> SeedPurgeableAndLatestClosedInvitationsAsync(
        IServiceProvider services, Guid tenantId, Guid inviterUserId, DateTime nowUtc)
    {
        Guid olderId = Guid.Empty;
        Guid newerId = Guid.Empty;
        await using var scope = services.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(__ =>
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var member = Member.Invite(inviterUserId);
            var destination = InvitationIdentity.ForEmail(
                Email.Create($"doble-{Guid.NewGuid():N}@example.test").Value);

            var older = Invitation.Issue(
                member.Id,
                inviterUserId,
                destination,
                "email",
                $"hash-old-{Guid.NewGuid():N}",
                nowUtc.AddDays(-45),
                TimeSpan.FromDays(7));
            Assert.True(older.Revoke(nowUtc.AddDays(-44)).IsSuccess);

            var newer = Invitation.Issue(
                member.Id,
                inviterUserId,
                destination,
                "email",
                $"hash-new-{Guid.NewGuid():N}",
                nowUtc.AddDays(-5),
                TimeSpan.FromDays(7));
            Assert.True(newer.Revoke(nowUtc.AddDays(-4)).IsSuccess);

            olderId = older.Id;
            newerId = newer.Id;
            db.AddRange(member, older, newer);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return (olderId, newerId);
    }

    private static async Task<DateTime?> ReadInvitationExpiryRecordedAtAsync(
        IServiceProvider services, Guid tenantId, Guid invitationId)
    {
        await using var scope = services.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Invitations
            .AsNoTracking()
            .Where(row => row.Id == invitationId)
            .Select(row => row.ExpiryRecordedAtUtc)
            .SingleAsync(Ct);
    }

    private static async Task<bool> InvitationExistsAsync(IServiceProvider services, Guid tenantId, Guid invitationId)
    {
        await using var scope = services.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Invitations
            .AsNoTracking()
            .AnyAsync(row => row.Id == invitationId, Ct);
    }

    internal sealed record ProbeSnapshot(string[] Commands, Guid[] EnteredTenants);

    internal sealed class TenantEntrySqlProbe : DbCommandInterceptor
    {
        private readonly ConcurrentQueue<string> commands = new();
        private readonly ConcurrentQueue<Guid> enteredTenants = new();
        private volatile bool armed;

        public void Arm()
        {
            while (commands.TryDequeue(out _)) { }
            while (enteredTenants.TryDequeue(out _)) { }
            armed = true;
        }

        public void Entered(Guid tenantId)
        {
            if (armed) enteredTenants.Enqueue(tenantId);
        }

        public ProbeSnapshot Disarm()
        {
            armed = false;
            return new([.. commands], [.. enteredTenants.Distinct()]);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        private void Record(DbCommand command)
        {
            if (!armed) return;
            var sql = command.CommandText;
            if (sql.Contains("set_config('app.tenant_id'", StringComparison.Ordinal))
            {
                foreach (DbParameter parameter in command.Parameters)
                {
                    if (parameter.Value is string text && Guid.TryParse(text, out var tenantId))
                    {
                        enteredTenants.Enqueue(tenantId);
                    }
                }

                return;
            }

            commands.Enqueue(sql);
        }
    }
}
