using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// KAN-708: los lugares de las consultas del Inicio, en PostgreSQL real y con varias reservas a la vez (como varias copias y
/// oyentes): una organización nunca pasa su tope, otra no espera detrás de ella, la que sobra espera sin ocupar el oyente y
/// sabe cuántas tiene antes, y la clave de Plataforma nunca pasa su tope entre todas. Los topes se bajan por la configuración
/// de Plataforma (3 por organización y 5 con la clave de Plataforma), como lo haría el operador.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantTurnPlacesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Forty_turns_of_one_organization_never_take_more_than_its_places_and_another_starts_at_once()
    {
        await using var factory = new ApiFactory { BackgroundJobs = false };
        await factory.InitializeAsync();
        await LimitAsync(factory, perOrganization: 3, platformKey: 5);
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var acme = Guid.NewGuid();
        var beta = Guid.NewGuid();
        var acmeTurns = await SeedAsync(factory, acme, 40, AssistantKeyFunding.OwnKey, nowUtc.AddMinutes(-1));
        var betaTurn = (await SeedAsync(factory, beta, 1, AssistantKeyFunding.OwnKey, nowUtc))[0];

        var reserved = await ReserveAllAsync(factory, [.. acmeTurns, betaTurn]);

        Assert.Contains(betaTurn, reserved);
        Assert.Equal(3, reserved.Count(acmeTurns.Contains));
        var rows = await WorksAsync(factory);
        Assert.Equal(3, rows.Count(row => row.ScopeTenantId == acme && row.Status == AssistantTurnStatus.Running));
        Assert.Equal(37, rows.Count(row => row.ScopeTenantId == acme && row.Status == AssistantTurnStatus.Pending));

        // Las que empezaron con lugar de sobra despertaron a la siguiente; al llegarles su sobre, vuelven a esperar sin empezar.
        Assert.Empty(await ReserveAllAsync(factory, acmeTurns));
        rows = await WorksAsync(factory);
        Assert.Equal(3, rows.Count(row => row.ScopeTenantId == acme && row.Status == AssistantTurnStatus.Running));
        Assert.Equal(37, rows.Count(row => row.ScopeTenantId == acme && row.Status == AssistantTurnStatus.Pending && row.QueuedAtUtc != null));
        Assert.All(rows.Where(row => row.QueuedAtUtc != null), row => Assert.Null(row.LeaseId));

        // La consulta 11 de Acme dice cuántas tiene antes: las 7 pendientes más viejas que ella (la 4 a la 10).
        var eleventh = await QueueAsync(factory, acmeTurns[10]);
        Assert.Equal(new AssistantQueueEventResponse(acmeTurns[10], true, 7), eleventh);
        Assert.Null(await QueueAsync(factory, betaTurn));

        // Una que termina despierta a una sola, la más vieja que espera; al reservarse, Acme sigue con 3.
        var first = reserved.First(acmeTurns.Contains);
        await FinishAsync(factory, first);
        rows = await WorksAsync(factory);
        var woken = Assert.Single(rows, row => row.ScopeTenantId == acme && row.Status == AssistantTurnStatus.Pending && row.QueuedAtUtc == null);
        Assert.Equal(acmeTurns[3], woken.Id);

        var again = await ReserveAllAsync(factory, acmeTurns);
        Assert.Equal([acmeTurns[3]], again);
        rows = await WorksAsync(factory);
        Assert.Equal(3, rows.Count(row => row.ScopeTenantId == acme && row.Status == AssistantTurnStatus.Running));
        Assert.Equal(new AssistantQueueEventResponse(acmeTurns[10], true, 6), await QueueAsync(factory, acmeTurns[10]));
    }

    [Fact]
    public async Task With_the_platform_key_the_turns_of_every_organization_never_take_more_than_its_places()
    {
        await using var factory = new ApiFactory { BackgroundJobs = false };
        await factory.InitializeAsync();
        await LimitAsync(factory, perOrganization: 3, platformKey: 5);
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        List<Guid> platformTurns = [];
        for (var organization = 0; organization < 4; organization++)
            platformTurns.AddRange(await SeedAsync(factory, Guid.NewGuid(), 4, AssistantKeyFunding.PlatformKey, nowUtc.AddMinutes(-1)));
        var ownKey = Guid.NewGuid();
        var ownTurns = await SeedAsync(factory, ownKey, 3, AssistantKeyFunding.OwnKey, nowUtc);

        var reserved = await ReserveAllAsync(factory, [.. platformTurns, .. ownTurns]);

        Assert.Equal(5, reserved.Count(platformTurns.Contains));
        Assert.Equal(3, reserved.Count(ownTurns.Contains));
        var rows = await WorksAsync(factory);
        Assert.All(rows.GroupBy(row => row.ScopeTenantId),
            group => Assert.True(group.Count(row => row.Status == AssistantTurnStatus.Running) <= 3));
        Assert.Equal(5, rows.Count(row => row.Funding == AssistantKeyFunding.PlatformKey && row.Status == AssistantTurnStatus.Running));

        // La que termina con la clave de Plataforma deja su lugar a otra organización que espera.
        var done = reserved.First(platformTurns.Contains);
        await FinishAsync(factory, done);
        var again = await ReserveAllAsync(factory, platformTurns);
        Assert.Single(again);
        rows = await WorksAsync(factory);
        Assert.Equal(5, rows.Count(row => row.Funding == AssistantKeyFunding.PlatformKey && row.Status == AssistantTurnStatus.Running));
    }

    [Fact]
    public async Task A_freed_platform_key_place_wakes_the_oldest_turn_whose_organization_has_room()
    {
        await using var factory = new ApiFactory { BackgroundJobs = false };
        await factory.InitializeAsync();
        await LimitAsync(factory, perOrganization: 1, platformKey: 2);
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var acme = await SeedAsync(factory, Guid.NewGuid(), 2, AssistantKeyFunding.PlatformKey, nowUtc.AddMinutes(-3));
        var beta = (await SeedAsync(factory, Guid.NewGuid(), 1, AssistantKeyFunding.PlatformKey, nowUtc.AddMinutes(-2)))[0];
        var gamma = (await SeedAsync(factory, Guid.NewGuid(), 1, AssistantKeyFunding.PlatformKey, nowUtc.AddMinutes(-1)))[0];

        // Corren la primera de Acme y Beta; esperan la segunda de Acme (la más vieja, sin lugar en Acme) y Gamma.
        // Como conjunto: Guid.CreateVersion7 no ordena dentro del mismo milisegundo.
        Assert.True(new HashSet<Guid>([acme[0], beta]).SetEquals(await ReserveAllAsync(factory, [acme[0], beta])));
        Assert.Empty(await ReserveAllAsync(factory, [acme[1], gamma]));

        // Beta termina: se despierta Gamma, que sí puede arrancar, y no la segunda de Acme.
        await FinishAsync(factory, beta);
        var rows = await WorksAsync(factory);
        var woken = Assert.Single(rows, row => row.Status == AssistantTurnStatus.Pending && row.QueuedAtUtc == null);
        Assert.Equal(gamma, woken.Id);
        Assert.Equal([gamma], await ReserveAllAsync(factory, [acme[1], gamma]));
    }

    [Fact]
    public async Task A_turn_of_a_crashed_copy_waits_for_its_place_again_instead_of_passing_the_limit()
    {
        await using var factory = new ApiFactory { BackgroundJobs = false };
        await factory.InitializeAsync();
        await LimitAsync(factory, perOrganization: 1, platformKey: 5);
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var turns = await SeedAsync(factory, Guid.NewGuid(), 2, AssistantKeyFunding.OwnKey, nowUtc.AddMinutes(-1));
        Assert.Equal([turns[0]], await ReserveAllAsync(factory, turns));

        // La copia que reclamó la primera se cae antes de llamar al proveedor: su lease vence y la segunda toma el lugar.
        using (var scope = factory.Services.CreateScope())
        {
            var expiredAtUtc = nowUtc.AddMinutes(-1);
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
                UPDATE platform."AssistantTurnWorks" SET "LeaseExpiresAtUtc" = {expiredAtUtc} WHERE "Id" = {turns[0]}
                """, Ct);
        }
        Assert.Equal([turns[1]], await ReserveAllAsync(factory, [turns[1]]));

        // La guardia de la primera la vuelve a reservar: no arranca por encima del tope, espera su lugar.
        Assert.Empty(await ReserveAllAsync(factory, [turns[0]]));
        var rows = await WorksAsync(factory);
        Assert.Single(rows, row => row.Status == AssistantTurnStatus.Running);
        var waiting = Assert.Single(rows, row => row.Id == turns[0]);
        Assert.Equal(AssistantTurnStatus.Pending, waiting.Status);
        Assert.NotNull(waiting.QueuedAtUtc);
        Assert.Null(waiting.LeaseId);
    }

    [Fact]
    public async Task An_expired_lease_does_not_come_back_over_the_limit_after_another_took_its_place()
    {
        await using var factory = new ApiFactory { BackgroundJobs = false };
        await factory.InitializeAsync();
        await LimitAsync(factory, perOrganization: 1, platformKey: 5);
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var turns = await SeedAsync(factory, Guid.NewGuid(), 2, AssistantKeyFunding.OwnKey, nowUtc.AddMinutes(-1));
        Assert.Equal([turns[0]], await ReserveAllAsync(factory, turns));

        // Con el lease vencido y nadie en su lugar, el latido vuelve a pasar por la admisión y renueva.
        await ExpireAsync(factory, turns[0], nowUtc.AddMinutes(-1));
        Assert.True(await RenewAsync(factory, turns[0]));

        // Vence otra vez y la admisión le da el lugar a la segunda: la primera ya no renueva ni reclama, y queda una sola viva.
        await ExpireAsync(factory, turns[0], nowUtc.AddMinutes(-1));
        Assert.Equal([turns[1]], await ReserveAllAsync(factory, [turns[1]]));
        Assert.False(await RenewAsync(factory, turns[0]));
        var rows = await WorksAsync(factory);
        Assert.True(rows.Single(row => row.Id == turns[0]).LeaseExpiresAtUtc <= nowUtc);
        Assert.Single(rows, row => row.Status == AssistantTurnStatus.Running && row.LeaseExpiresAtUtc > nowUtc);
    }

    private static async Task ExpireAsync(ApiFactory factory, Guid turnId, DateTime expiredAtUtc)
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
            UPDATE platform."AssistantTurnWorks" SET "LeaseExpiresAtUtc" = {expiredAtUtc} WHERE "Id" = {turnId}
            """, Ct);
    }

    /// <summary>Lo que hacen el latido y el reclamo del writer con el lease, en su transacción.</summary>
    private static async Task<bool> RenewAsync(ApiFactory factory, Guid turnId)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var renewed = false;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var work = await services.GetRequiredService<IAssistantTurnRepository>().GetWorkAsync(turnId, true, ct);
            Assert.NotNull(work);
            renewed = await services.GetRequiredService<AssistantTurnSignalIssuer>()
                .RenewAsync(work, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
        return renewed;
    }

    internal static async Task LimitAsync(ApiFactory factory, int perOrganization, int platformKey)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var settings = await db.Set<AssistantPlatformSettings>().SingleOrDefaultAsync(ct);
            if (settings is null)
            {
                settings = AssistantPlatformSettings.Create(true, new Money(0m, CurrencyCode.Create(AssistantContractPolicy.BillingCurrency).Value));
                db.Add(settings);
            }
            settings.UpdateTurnPlaces(perOrganization, platformKey);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty,
                "Assistant fixture turn places", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
    }

    internal static async Task<List<Guid>> SeedAsync(ApiFactory factory, Guid tenantId, int count, AssistantKeyFunding funding, DateTime createdAtUtc)
    {
        List<Guid> ids = [.. Enumerable.Range(0, count).Select(_ => Guid.CreateVersion7())];
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            for (var index = 0; index < ids.Count; index++)
                db.Add(AssistantTurnWork.Create(ids[index], Guid.NewGuid(), Access.Business, tenantId, TenantKind.Business, "es-AR",
                    "America/Argentina/Buenos_Aires", null, Guid.NewGuid(), "fixture-model", "Low", funding,
                    createdAtUtc.AddMilliseconds(index), createdAtUtc.AddHours(1)));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
        return ids;
    }

    /// <summary>Todas a la vez, cada una en su scope, como los oyentes de varias copias.</summary>
    private static async Task<IReadOnlyList<Guid>> ReserveAllAsync(ApiFactory factory, IEnumerable<Guid> turnIds)
    {
        var results = await Task.WhenAll(turnIds.Select(turnId => Task.Run(async () =>
        {
            using var scope = factory.Services.CreateScope();
            var reserved = await scope.ServiceProvider.GetRequiredService<IAssistantTurnDiscoveryService>().ReserveAsync(turnId, Ct);
            Assert.True(reserved.IsSuccess, reserved.Error.Code);
            return reserved.Value?.TurnId;
        }, Ct)));
        return [.. results.OfType<Guid>()];
    }

    private static async Task<AssistantQueueEventResponse?> QueueAsync(ApiFactory factory, Guid turnId)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var work = await services.GetRequiredService<IAssistantTurnRepository>().GetWorkAsync(turnId, false, Ct);
        Assert.NotNull(work);
        return await services.GetRequiredService<AssistantTurnQueueGuard>()
            .ReadAsync(work, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, Ct);
    }

    /// <summary>Lo que hace el writer al terminar: cierra la consulta y despierta a la que sigue, en la misma transacción.</summary>
    private static async Task FinishAsync(ApiFactory factory, Guid turnId)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var work = await services.GetRequiredService<IAssistantTurnRepository>().GetWorkAsync(turnId, true, ct);
            Assert.NotNull(work);
            work.Finish("Complete");
            await services.GetRequiredService<AssistantTurnSignalIssuer>()
                .WakeAfterFinishAsync(work, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
    }

    private static async Task<List<AssistantTurnWork>> WorksAsync(ApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantTurnWork>().AsNoTracking().ToListAsync(Ct);
    }
}
