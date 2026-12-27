using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>
/// KAN-676 (revisión del #76): el webhook trae <c>entry.time</c> en segundos enteros y la sincronización guarda la hora de la
/// lista con milisegundos. Las dos se comparan al segundo, y la limpieza de la sincronización usa la hora exacta.
/// </summary>
public sealed class WhatsAppTemplateStateWriterTests
{
    private const string WabaId = "waba-second";
    private static readonly DateTime SecondUtc = new(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid OwnerId = Guid.NewGuid();

    [Fact]
    public async Task A_webhook_of_the_same_second_as_the_synced_list_still_applies()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(SecondUtc.AddMilliseconds(300)));
        var stale = WhatsAppTemplateState.Create(WabaId, "vieja", "es_AR", WhatsAppTemplateCategory.Utility, clock.GetUtcNow().UtcDateTime);
        var rows = new List<WhatsAppTemplateState> { stale };
        var writer = Writer(rows, [], clock);
        var listedAtUtc = SecondUtc.AddMilliseconds(700);
        clock.SetUtcNow(new DateTimeOffset(listedAtUtc.AddMilliseconds(100)));

        await writer.ApplyAsync(WabaId,
            [new WhatsAppMetaTemplate("1", "aviso", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null)],
            listedAtUtc, CancellationToken.None);

        // La limpieza usa la hora exacta: lo escrito a los 300 ms y ausente de la lista pedida a los 700 ms se quita.
        Assert.DoesNotContain(stale, rows);
        var state = Assert.Single(rows);

        await writer.ApplyAsync(WabaId,
            [new WhatsAppMetaTemplate("1", "aviso", "es_AR", WhatsAppTemplateStatus.Paused, null, null) { OccurredAtUtc = SecondUtc }],
            null, CancellationToken.None);

        Assert.Equal(WhatsAppTemplateStatus.Paused, state.Status);
    }

    /// <summary>
    /// Una difusión que espera el cupo diario se entera cuando su plantilla deja de servir. Lo que Meta repite sin cambiar nada, y una plantilla
    /// que recién aparece, no avisan.
    /// </summary>
    [Fact]
    public async Task Only_what_changes_whether_a_template_can_be_sent_wakes_the_broadcasts_of_its_organization()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(SecondUtc));
        var signals = new List<IQueuedMessage>();
        var rows = new List<WhatsAppTemplateState>();
        var writer = Writer(rows, signals, clock);
        Task ApplyAsync(WhatsAppTemplateStatus status, WhatsAppTemplateCategory category, bool deleted = false)
        {
            clock.Advance(TimeSpan.FromMinutes(1));
            return writer.ApplyAsync(WabaId, [new WhatsAppMetaTemplate("1", "promo", "es_AR", status, category, null)
            { OccurredAtUtc = clock.GetUtcNow().UtcDateTime, Deleted = deleted }], null, CancellationToken.None);
        }

        await ApplyAsync(WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Marketing);
        await ApplyAsync(WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Marketing);
        Assert.Empty(signals);

        await ApplyAsync(WhatsAppTemplateStatus.Paused, WhatsAppTemplateCategory.Marketing);
        await ApplyAsync(WhatsAppTemplateStatus.Paused, WhatsAppTemplateCategory.Utility);
        await ApplyAsync(WhatsAppTemplateStatus.Paused, WhatsAppTemplateCategory.Utility, deleted: true);
        Assert.Empty(rows);
        Assert.Equal(Enumerable.Repeat(new RecheckWhatsAppBroadcasts(OwnerId), 3), signals);
    }

    private static WhatsAppTemplateStateWriter Writer(List<WhatsAppTemplateState> rows, List<IQueuedMessage> signals, TimeProvider clock) =>
        new(States(rows), ActiveAccount(), new WhatsAppBroadcastTriggerIssuer(new FakeTenantContext(), InterfaceStub.Of<IMessageQueue>(new()
        {
            [nameof(IMessageQueue.SendAsync)] = args => { signals.Add((IQueuedMessage)args[0]!); return Task.CompletedTask; },
        }), InterfaceStub.Of<IOrganizationTurnQueue>([]), clock), clock);

    private static IWhatsAppTemplateStateRepository States(List<WhatsAppTemplateState> rows) =>
        InterfaceStub.Of<IWhatsAppTemplateStateRepository>(new()
        {
            ["LockAsync"] = _ => Task.CompletedTask,
            ["ListAsync"] = _ => Task.FromResult<IReadOnlyList<WhatsAppTemplateState>>(rows.ToList()),
            ["Add"] = args => { rows.Add((WhatsAppTemplateState)args[0]!); return null; },
            ["Remove"] = args => { rows.Remove((WhatsAppTemplateState)args[0]!); return null; },
        });

    private static IWhatsAppChannelReader ActiveAccount() =>
        InterfaceStub.Of<IWhatsAppChannelReader>(new()
        {
            [nameof(IWhatsAppChannelReader.HasActiveAccountAsync)] = _ => Task.FromResult(true),
            [nameof(IWhatsAppChannelReader.FindWabaOwnerAsync)] = _ => Task.FromResult<WhatsAppWabaOwnerRow?>(new WhatsAppWabaOwnerRow(OwnerId)),
        });
}
