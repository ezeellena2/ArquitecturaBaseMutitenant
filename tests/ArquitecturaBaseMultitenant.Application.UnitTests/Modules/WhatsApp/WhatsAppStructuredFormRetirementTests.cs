using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>
/// E17 · B12: lo que WhatsApp le dice a Forms de cada versión, sumado entre sus WABA. Los envíos abiertos se suman y vale el último
/// vencimiento; prima NeedsAttention, después Uncertain y después Pending; con un binding sin marcar la versión todavía no está
/// retirada, y Deprecated va solo con todos deprecados, con la última fecha. A un deprecado no se le preguntan las sesiones.
/// </summary>
public sealed class WhatsAppStructuredFormRetirementTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_version_adds_up_its_wabas_and_only_the_live_bindings_are_asked_for_sessions()
    {
        Guid pending = Guid.NewGuid(), deprecated = Guid.NewGuid(), unmarked = Guid.NewGuid(), attention = Guid.NewGuid();
        WhatsAppFlowRetirementRow Binding(Guid versionId, WhatsAppFlowDeprecationState? state, DateTime? atUtc = null) =>
            new(Guid.NewGuid(), versionId, state, atUtc);
        WhatsAppFlowRetirementRow[] bindings =
        [
            Binding(pending, WhatsAppFlowDeprecationState.Pending),
            Binding(pending, WhatsAppFlowDeprecationState.Deprecated, NowUtc.AddDays(-1)),
            Binding(deprecated, WhatsAppFlowDeprecationState.Deprecated, NowUtc.AddDays(-3)),
            Binding(deprecated, WhatsAppFlowDeprecationState.Deprecated, NowUtc.AddDays(-2)),
            Binding(unmarked, WhatsAppFlowDeprecationState.Deprecated, NowUtc.AddDays(-2)),
            Binding(unmarked, state: null),
            Binding(unmarked, state: null),
            Binding(attention, WhatsAppFlowDeprecationState.Uncertain),
            Binding(attention, WhatsAppFlowDeprecationState.NeedsAttention),
        ];
        var sessions = new[]
        {
            new WhatsAppFlowOpenSessionsRow(bindings[0].BindingId, NowUtc.AddHours(2), 1),
            new WhatsAppFlowOpenSessionsRow(bindings[5].BindingId, NowUtc.AddHours(3), 2),
            new WhatsAppFlowOpenSessionsRow(bindings[6].BindingId, NowUtc.AddHours(8), 4),
        };
        var asked = new List<(Guid[] BindingIds, DateTime NowUtc)>();
        var channel = Channel(bindings, sessions, asked);

        var states = (await channel.GetRetirementAsync([pending, deprecated, unmarked, attention, Guid.NewGuid()], Ct))
            .ToDictionary(state => state.VersionId);

        var (askedIds, askedAt) = Assert.Single(asked);
        Assert.Equal(NowUtc, askedAt);
        Assert.Equal(new[] { 0, 5, 6, 7, 8 }.Select(index => bindings[index].BindingId).Order(), askedIds.Order());
        Assert.Equal(new StructuredRetirementState(pending, 1, NowUtc.AddHours(2), StructuredDeprecationState.Pending, null), states[pending]);
        Assert.Equal(new StructuredRetirementState(deprecated, 0, null, StructuredDeprecationState.Deprecated, NowUtc.AddDays(-2)),
            states[deprecated]);
        Assert.Equal(new StructuredRetirementState(unmarked, 6, NowUtc.AddHours(8), State: null, DeprecatedAtUtc: null), states[unmarked]);
        Assert.Equal(StructuredDeprecationState.NeedsAttention, states[attention].State);
        Assert.Equal(4, states.Count);
    }

    [Fact]
    public async Task Without_flows_or_with_everything_deprecated_no_session_is_read()
    {
        var asked = new List<(Guid[] BindingIds, DateTime NowUtc)>();
        Assert.Empty(await Channel([], [], asked).GetRetirementAsync([Guid.NewGuid()], Ct));
        Assert.Empty(await Channel([], [], asked).GetRetirementAsync([], Ct));

        var versionId = Guid.NewGuid();
        var done = await Channel([new WhatsAppFlowRetirementRow(Guid.NewGuid(), versionId, WhatsAppFlowDeprecationState.Deprecated, NowUtc)],
            [], asked).GetRetirementAsync([versionId], Ct);

        Assert.Equal([new StructuredRetirementState(versionId, 0, null, StructuredDeprecationState.Deprecated, NowUtc)], done);
        Assert.Empty(asked);
    }

    private static WhatsAppStructuredFormChannel Channel(WhatsAppFlowRetirementRow[] bindings, WhatsAppFlowOpenSessionsRow[] sessions,
        List<(Guid[] BindingIds, DateTime NowUtc)> asked)
    {
        var bindingReader = InterfaceStub.Of<IWhatsAppFlowBindingReader>(new()
        {
            ["ListRetirementAsync"] = args => Task.FromResult<IReadOnlyList<WhatsAppFlowRetirementRow>>(
                [.. bindings.Where(row => ((IReadOnlyCollection<Guid>)args[0]!).Contains(row.VersionId))]),
        });
        var sessionReader = InterfaceStub.Of<IWhatsAppFlowSessionReader>(new()
        {
            ["ListOpenSessionsAsync"] = args =>
            {
                Guid[] ids = [.. (IReadOnlyCollection<Guid>)args[0]!];
                asked.Add((ids, (DateTime)args[1]!));
                return Task.FromResult<IReadOnlyList<WhatsAppFlowOpenSessionsRow>>([.. sessions.Where(row => ids.Contains(row.BindingId))]);
            },
        });
        return new WhatsAppStructuredFormChannel(
            InterfaceStub.Of<IWhatsAppChannelReader>([]),
            InterfaceStub.Of<IWhatsAppTokenProtector>([]),
            InterfaceStub.Of<IWhatsAppFlowClient>([]),
            bindingReader,
            InterfaceStub.Of<IWhatsAppFlowPublicationService>([]),
            sessionReader,
            new FakeTimeProvider(new DateTimeOffset(NowUtc)), resolution: null!);
    }
}
