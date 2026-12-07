using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// E17 · B12: lo que dice el canal de cada formulario se suma sobre todas sus versiones, con una sola pregunta por lote. Los envíos
/// abiertos se suman y vale el vencimiento más lejano; en el retiro prima NeedsAttention, después Uncertain y después Pending, una
/// versión que el canal todavía no marcó también espera, y Deprecated va solo con todas deprecadas, con la última fecha.
/// </summary>
public sealed class FormRetirementBuilderTests
{
    private static readonly DateTime StartUtc = new(2026, 12, 7, 9, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_version_of_a_form_adds_up_and_the_worst_retirement_wins()
    {
        Guid pending = Guid.NewGuid(), deprecated = Guid.NewGuid(), attention = Guid.NewGuid(), uncertain = Guid.NewGuid(),
            withoutFlow = Guid.NewGuid();
        var versions = new Dictionary<Guid, Guid[]>
        {
            [pending] = [Guid.NewGuid(), Guid.NewGuid()],
            [deprecated] = [Guid.NewGuid(), Guid.NewGuid()],
            [attention] = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()],
            [uncertain] = [Guid.NewGuid(), Guid.NewGuid()],
            [withoutFlow] = [Guid.NewGuid()],
        };
        var states = new[]
        {
            // Una deprecada y otra que el canal todavía no marcó, con dos envíos abiertos: sigue esperando.
            new StructuredRetirementState(versions[pending][0], 0, null, StructuredDeprecationState.Deprecated, StartUtc),
            new StructuredRetirementState(versions[pending][1], 2, StartUtc.AddHours(5), State: null, DeprecatedAtUtc: null),
            new StructuredRetirementState(versions[deprecated][0], 0, null, StructuredDeprecationState.Deprecated, StartUtc),
            new StructuredRetirementState(versions[deprecated][1], 0, null, StructuredDeprecationState.Deprecated, StartUtc.AddDays(1)),
            new StructuredRetirementState(versions[attention][0], 1, StartUtc.AddHours(1), StructuredDeprecationState.Uncertain, null),
            new StructuredRetirementState(versions[attention][1], 3, StartUtc.AddHours(9), StructuredDeprecationState.NeedsAttention, null),
            new StructuredRetirementState(versions[attention][2], 0, null, StructuredDeprecationState.Pending, null),
            new StructuredRetirementState(versions[uncertain][0], 0, null, StructuredDeprecationState.Pending, null),
            new StructuredRetirementState(versions[uncertain][1], 0, null, StructuredDeprecationState.Uncertain, null),
            // Una versión que no pidió nadie no cuenta.
            new StructuredRetirementState(Guid.NewGuid(), 7, StartUtc.AddDays(9), StructuredDeprecationState.NeedsAttention, null),
        };
        var asked = new List<IReadOnlyCollection<Guid>>();
        var builder = Builder(versions, states, asked);

        var described = await builder.DescribeAsync([.. versions.Keys], Ct);

        Assert.Equal(versions.Values.SelectMany(ids => ids).Order(), Assert.Single(asked).Order());
        Assert.Equal(new FormRetirementBuilder.ChannelState(2, StartUtc.AddHours(5),
            new FormRetirementResponse(FormRetirementState.Pending, null)), described[pending]);
        Assert.Equal(new FormRetirementBuilder.ChannelState(0, null,
            new FormRetirementResponse(FormRetirementState.Deprecated, StartUtc.AddDays(1))), described[deprecated]);
        Assert.Equal(new FormRetirementBuilder.ChannelState(4, StartUtc.AddHours(9),
            new FormRetirementResponse(FormRetirementState.NeedsAttention, null)), described[attention]);
        Assert.Equal(FormRetirementState.Uncertain, described[uncertain].Retirement.State);
        Assert.False(described.ContainsKey(withoutFlow));
        Assert.Equal(4, described.Count);
    }

    [Fact]
    public async Task Without_forms_or_without_versions_the_channel_is_not_asked()
    {
        var asked = new List<IReadOnlyCollection<Guid>>();
        var draft = Guid.NewGuid();
        var builder = Builder(new Dictionary<Guid, Guid[]> { [draft] = [] }, [], asked);

        Assert.Empty(await builder.DescribeAsync([], Ct));
        Assert.Empty(await builder.DescribeAsync([draft], Ct));
        Assert.Empty(asked);
    }

    private static FormRetirementBuilder Builder(Dictionary<Guid, Guid[]> versions, StructuredRetirementState[] states,
        List<IReadOnlyCollection<Guid>> asked)
    {
        var reader = InterfaceStub.Of<IFormReader>(new()
        {
            ["ListVersionsOfFormsAsync"] = args => Task.FromResult<IReadOnlyList<FormVersionOfFormRow>>(
                [.. ((IReadOnlyCollection<Guid>)args[0]!).SelectMany(formId => versions.GetValueOrDefault(formId, [])
                    .Select(versionId => new FormVersionOfFormRow(formId, versionId)))]),
        });
        var channel = InterfaceStub.Of<IStructuredFormChannel>(new()
        {
            ["GetRetirementAsync"] = args =>
            {
                asked.Add([.. (IReadOnlyCollection<Guid>)args[0]!]);
                return Task.FromResult<IReadOnlyList<StructuredRetirementState>>(states);
            },
        });
        return new FormRetirementBuilder(reader, channel);
    }
}
