using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.StructuredData;

/// <summary>
/// <see cref="StructuredRetirementRules.Combine"/>: la precedencia del retiro que suman el canal (las WABA de una versión) y Forms (las
/// versiones de un formulario), escrita una sola vez en el núcleo (E17).
/// </summary>
public sealed class StructuredRetirementRulesTests
{
    private const StructuredDeprecationState Pending = StructuredDeprecationState.Pending;
    private const StructuredDeprecationState Uncertain = StructuredDeprecationState.Uncertain;
    private const StructuredDeprecationState Deprecated = StructuredDeprecationState.Deprecated;
    private const StructuredDeprecationState NeedsAttention = StructuredDeprecationState.NeedsAttention;

    public static TheoryData<StructuredDeprecationState?[], StructuredDeprecationState?> Cases() => new()
    {
        { [Deprecated, Pending, Uncertain, NeedsAttention], NeedsAttention },
        { [null, Deprecated, Pending, Uncertain], Uncertain },
        { [Deprecated, null, Pending], Pending },
        { [Deprecated, null], null },
        { [Deprecated, Deprecated], Deprecated },
        { [], null },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Combine_takes_needs_attention_then_uncertain_then_pending_and_deprecated_only_when_all_are(
        StructuredDeprecationState?[] parts, StructuredDeprecationState? expected) =>
        Assert.Equal(expected, StructuredRetirementRules.Combine(parts));
}
