using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Lo que dice el canal de cada formulario (E17, B12), sumado sobre todas sus versiones: los envíos abiertos, el vencimiento más
/// lejano y en qué va el retiro de sus Flows. Una consulta de versiones y una sola pregunta al canal por lote, siempre fuera de toda
/// transacción (ningún módulo llama al otro adentro de la suya). Sin canal, o sin versiones con un Flow, el formulario no aparece.
/// </summary>
internal sealed class FormRetirementBuilder(IFormReader reader, IStructuredFormChannel channel)
{
    private static readonly IReadOnlyDictionary<Guid, ChannelState> None = new Dictionary<Guid, ChannelState>();

    /// <summary>
    /// Por formulario: los envíos abiertos (sesiones vigentes y respuestas recibidas a tiempo sin capturar) y el último vencimiento de
    /// todas sus versiones, y el retiro, que el que llama usa solo en uno dado de baja.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, ChannelState>> DescribeAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(formIds);
        if (formIds.Count == 0) return None;
        var versions = await reader.ListVersionsOfFormsAsync(formIds, ct);
        if (versions.Count == 0) return None;

        var formOf = versions.ToDictionary(row => row.VersionId, row => row.FormId);
        var states = await channel.GetRetirementAsync(formOf.Keys, ct);
        return states
            .Where(state => formOf.ContainsKey(state.VersionId))
            .GroupBy(state => formOf[state.VersionId])
            .ToDictionary(group => group.Key, group => Summarize([.. group]));
    }

    private static ChannelState Summarize(StructuredRetirementState[] versions) => new(
        versions.Sum(version => version.OpenSends),
        versions.Max(version => version.LastExpiresAtUtc),
        RetirementOf(versions));

    // Entre varias versiones prima NeedsAttention, después Uncertain y después Pending; una versión que el canal todavía no marcó
    // retirada también espera. Deprecated, solo con todas deprecadas, y con la última fecha.
    private static FormRetirementResponse RetirementOf(StructuredRetirementState[] versions)
    {
        if (versions.Any(version => version.State == StructuredDeprecationState.NeedsAttention))
            return new FormRetirementResponse(FormRetirementState.NeedsAttention, DeprecatedAtUtc: null);
        if (versions.Any(version => version.State == StructuredDeprecationState.Uncertain))
            return new FormRetirementResponse(FormRetirementState.Uncertain, DeprecatedAtUtc: null);
        return versions.All(version => version.State == StructuredDeprecationState.Deprecated)
            ? new FormRetirementResponse(FormRetirementState.Deprecated, versions.Max(version => version.DeprecatedAtUtc))
            : new FormRetirementResponse(FormRetirementState.Pending, DeprecatedAtUtc: null);
    }

    /// <summary>Lo del canal de un formulario: sus envíos abiertos, el último vencimiento y el retiro de sus Flows.</summary>
    internal sealed record ChannelState(int OpenSends, DateTime? LastExpiresAtUtc, FormRetirementResponse Retirement);
}
