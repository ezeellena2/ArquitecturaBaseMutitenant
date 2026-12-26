using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Mil personas contestan en el límite mientras su versión se retira (trabajo 13): dos copias procesan la cola, la limpieza de sesiones corre a
/// la vez y el retiro espera a la última respuesta. Es una medición: se corre a mano.
/// </summary>
public sealed class WhatsAppFlowRetirementLoadTests(ITestOutputHelper output)
{
    private const int People = 1000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task A_thousand_replies_at_the_limit_are_saved_once_and_only_then_the_version_is_retired()
    {
        await using var world = await FlowRetirementWorld.StartAsync();
        await using var other = world.NewHost();
        await FlowRetirementWorld.RunAsync(world.Host);
        await FlowRetirementWorld.RunAsync(other);
        var organization = await world.OrganizationAsync();
        var form = Guid.CreateVersion7();
        var flow = await world.FlowAsync(organization, form);
        var lastUtc = FlowRetirementWorld.UtcNow.AddSeconds(60);
        var sends = await SendAsync(world, organization, flow, lastUtc);
        for (var change = 0; change < 3; change++) await world.ChangeFormAsync(organization, form);
        await Parallel.ForEachAsync(sends, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = Ct },
            async (send, _) => await world.ReplyAsync(organization, send));
        Assert.True(FlowRetirementWorld.UtcNow < sends.Min(send => send.ExpiresAtUtc), "The replies did not get to the queue in time.");

        // La cola se empieza a procesar justo antes de que venzan, y la limpieza corre todo el tiempo en las dos copias.
        using var finished = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var cleaning = Task.WhenAll(CleanAsync(world.Host, finished.Token), CleanAsync(other, finished.Token));
        var wait = lastUtc.AddSeconds(-5) - FlowRetirementWorld.UtcNow;
        if (wait > TimeSpan.Zero) await Task.Delay(wait, Ct);
        await world.SettleRepliesAsync();
        await world.SettleRepliesAsync();
        var elapsed = Stopwatch.StartNew();
        var waiting = 0L;
        while ((await world.ReadAsync(flow)).DeprecationState != WhatsAppFlowDeprecationState.Deprecated && elapsed.Elapsed < TimeSpan.FromMinutes(5))
        {
            if (FlowRetirementWorld.UtcNow > lastUtc) waiting = Math.Max(waiting, await QueuedAsync(world));
            await Task.Delay(200, Ct);
        }

        await finished.CancelAsync();
        await cleaning;
        output.WriteLine($"{People} replies, {waiting} still queued after the last expiry, retired {elapsed.Elapsed.TotalSeconds:F1} s after the drain started.");
        // Una por el cambio repetido, el último vencimiento, el turno y poco más: no una por respuesta.
        var signals = await world.SignalCountAsync();
        output.WriteLine($"{signals} signals in all.");
        Assert.InRange(signals, 1, 50);
        await world.AssertRetiredOnceAsync(flow);
        Assert.True(waiting > 0, "Every reply was saved before the last expiry: the limit was not exercised.");
        Assert.Equal(People, world.Records.Saved.Count);
        Assert.Equal(People, world.Records.Saved.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal((long)People, await world.ScalarAsync<long>("""SELECT count(*) FROM tenant."WhatsAppFlowSessions" WHERE "State" = 'Completed'"""));
        Assert.True(await world.ScalarAsync<bool>("""
            SELECT (SELECT max("DeprecatedAtUtc") FROM tenant."WhatsAppFlowBindings") >= (SELECT max("ProcessedAtUtc") FROM identity."WhatsAppMessages")
            """), "The version was retired before the last reply was saved.");
    }

    /// <summary>Los envíos, que vencen en los últimos diez segundos, cada uno con la ubicación que la limpieza borra si nadie la espera.</summary>
    private static async Task<IReadOnlyList<FlowRetirementWorld.Send>> SendAsync(FlowRetirementWorld world,
        FlowRetirementWorld.ConnectedOrganization organization, WhatsAppFlowBinding flow, DateTime lastUtc)
    {
        var sends = new List<FlowRetirementWorld.Send>();
        foreach (var batch in Enumerable.Range(0, People).Chunk(250))
        {
            await world.SaveAsync(organization.Id, (services, _) =>
            {
                var protector = services.GetRequiredService<IPayloadProtector>();
                foreach (var index in batch)
                {
                    var (send, rows) = FlowRetirementWorld.NewSend(services, organization, flow, lastUtc.AddMilliseconds(-10 * index));
                    var session = rows.OfType<WhatsAppFlowSession>().Single();
                    session.RequestLocation("pendiente");
                    session.ResolveLocation(protector.Protect(WhatsAppFlowLocationPayload.Write(
                        new WhatsAppCapturedLocation(Guid.CreateVersion7(), new StructuredRecordLocation(-34.6m, -58.4m))), organization.Id));
                    services.GetRequiredService<ApplicationDbContext>().AddRange(rows);
                    sends.Add(send);
                }

                return Task.CompletedTask;
            });
        }

        return sends;
    }

    private static async Task CleanAsync(WebApplicationFactory<Program> host, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            await WhatsAppFlowSessionRetentionTests.CreateCleanupJob(host.Services).RunAsync(Ct);
            await Task.Delay(100, CancellationToken.None);
        }
    }

    private static Task<long> QueuedAsync(FlowRetirementWorld world) => world.ScalarAsync<long>("""
        SELECT count(*) FROM identity."WhatsAppMessages" WHERE "ProtectedFlowResponse" IS NOT NULL AND "ProcessedAtUtc" IS NULL
        """);
}
