using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>El motivo puede contener claves pegadas por error, incluso de un anillo que ya no se puede abrir.</summary>
public sealed partial class PlatformJiraConnectionTests
{
    [Fact]
    public async Task Jira_audit_rejects_embedded_keys_and_proof_but_keeps_a_legitimate_reason()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new Jira();
        await using var host = jira.Start(database);
        using var manager = Client(host);
        var actor = await OperatorAsync(host, manager);
        var initial = SuccessfulTest(await TestAsync(manager, Initial));
        var version = await SaveAsync(manager, 0, initial);
        var testId = SuccessfulTest(await TestAsync(manager, new { version, apiKey = Next }));
        var secrets = new[] { First, Next, testId.ToString("D"), testId.ToString("N").ToUpperInvariant() };
        foreach (var value in secrets)
        {
            var body = new { version, testId, reason = $"Rotación de {value} por vencimiento" };
            using var denied = await manager.PutAsJsonAsync(Path, body, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
        }
        Assert.Equal(version, await CurrentVersionAsync(manager));
        Assert.Single(await SettingsEventsAsync(host.Services, actor));

        const string reason = "Renovación por vencimiento";
        using var saved = await manager.PutAsJsonAsync(Path, new { version, testId, reason }, Ct);
        Assert.NotEqual(version, (await ReadAsync(saved)).GetProperty("version").GetUInt32());
        var events = await SettingsEventsAsync(host.Services, actor);
        Assert.Equal(2, events.Length);
        Assert.Contains(events, item => item.Reason == reason);
        var audit = JsonSerializer.Serialize(events);
        foreach (var value in secrets) Assert.DoesNotContain(value, audit, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Jira_audit_discards_free_text_when_recovering_an_unreadable_connection()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        uint version;
        await using (var host = new Jira().Start(database))
        {
            using var client = Client(host);
            await OperatorAsync(host, client);
            version = await SaveAsync(client, 0, SuccessfulTest(await TestAsync(client, Initial)));
        }

        // Otro anillo sobre la misma base. Al probar la clave anterior no se puede llamar al transporte.
        var jira = new Jira();
        await using var restarted = jira.Start(database);
        using var manager = Client(restarted);
        var actor = await OperatorAsync(restarted, manager);
        Assert.False((await TestAsync(manager, new { version })).GetProperty("success").GetBoolean());
        Assert.Empty(jira.Calls);
        version = await CurrentVersionAsync(manager);
        var testId = SuccessfulTest(await TestAsync(manager, new { version, apiKey = Next }));
        var body = new { version, testId, reason = $"Recuperación privada de {First}" };
        using var saved = await manager.PutAsJsonAsync(Path, body, Ct);
        version = (await ReadAsync(saved)).GetProperty("version").GetUInt32();
        Assert.True((await TestAsync(manager, new { version })).GetProperty("success").GetBoolean());
        Assert.Equal(new[] { Next, Next }, jira.Calls);

        var events = await SettingsEventsAsync(restarted.Services, actor);
        var audit = JsonSerializer.Serialize(events);
        foreach (var value in new[] { First, Next, "Recuperación privada", testId.ToString("D"), testId.ToString("N") })
            Assert.DoesNotContain(value, audit, StringComparison.OrdinalIgnoreCase);
        var recovery = Assert.Single(events, item => item.Reason != "Jira.Test");
        Assert.Equal("Jira.Recovery", recovery.Reason);
    }

    [Fact]
    public async Task Jira_proof_expiring_while_acquiring_the_lock_cannot_activate_or_leave_a_change_event()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new Jira();
        // Solo adelantamos el reloj de la conexión. La sesión y la prueba de segundo factor siguen vigentes.
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        await using var original = jira.Start(database);
        await using var host = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<IJiraConnectionService>(provider => ActivatorUtilities.CreateInstance<JiraConnectionService>(
                provider, new DelayedLock(provider.GetRequiredService<IJiraConnectionRepository>(), clock), clock))));
        using var manager = Client(host);
        var actor = await OperatorAsync(host, manager);
        var id = SuccessfulTest(await TestAsync(manager, Initial));
        var testedAt = clock.GetUtcNow();
        using var rejected = await manager.PutAsJsonAsync(Path, Save(0, id), Ct);
        Assert.Equal(testedAt + PlatformSession.RecentProofWindow, clock.GetUtcNow());
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        await AssertUnconfiguredAsync(manager);
        Assert.Empty(await SettingsEventsAsync(host.Services, actor));
    }

    private static async Task<SecurityEvent[]> SettingsEventsAsync(IServiceProvider services, Guid actor)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().SecurityEvents.AsNoTracking()
            .Where(item => item.ActorId == actor && item.Type == SecurityEventType.PlatformSettingsChanged).ToArrayAsync(Ct);
    }

    private sealed class DelayedLock(IJiraConnectionRepository inner, FakeTimeProvider clock) : IJiraConnectionRepository
    {
        public Task<PlatformJiraConnection?> FindAsync(CancellationToken ct) => inner.FindAsync(ct);
        public Task<string?> FindSiteAsync(CancellationToken ct) => inner.FindSiteAsync(ct);
        public void Add(PlatformJiraConnection row) => inner.Add(row);

        public async Task<PlatformJiraConnection?> GetForUpdateAsync(uint expectedVersion, CancellationToken ct)
        {
            var row = await inner.GetForUpdateAsync(expectedVersion, ct);
            clock.Advance(PlatformSession.RecentProofWindow);
            return row;
        }
    }
}
