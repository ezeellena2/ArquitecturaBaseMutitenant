using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Guarda y recupera lo que consultó una respuesta de un canal. Lo que no se puede recuperar entero no acredita nada.</summary>
internal sealed class AssistantChannelReadsBuilder(AssistantToolCatalog catalog)
{
    internal static string Write(IReadOnlyCollection<AssistantReadRequirement> reads) => JsonSerializer.Serialize(
        reads.Select(read => new StoredRead(read.Permissions, read.AnyOfPermissions, read.Modules,
            read.CompanyIds is null ? null : [.. read.CompanyIds.Order()], read.Recheck is not null || read.PendingItems.Count > 0, read.Proof)),
        AssistantTurnJson.Options);

    internal IReadOnlyList<AssistantReadRequirement>? Restore(string? stored)
    {
        if (stored is null) return null;
        StoredRead[]? rows;
        try { rows = JsonSerializer.Deserialize<StoredRead[]>(stored, AssistantTurnJson.Options); }
        catch (JsonException) { return null; }
        if (rows is null) return null;
        var reads = new List<AssistantReadRequirement>(rows.Length);
        foreach (var row in rows)
        {
            CapabilityReadCheck? check = null;
            if (row.NeedsProof)
            {
                // Una versión que ya no tiene esa lectura no puede comprobar que siga a la vista.
                if (row.Proof is not { } proof || catalog.Find(proof.Key, proof.Version) is not { } tool) return null;
                check = CapabilityReadCheck.Restore(tool.Capability, proof.Arguments, proof.Matches);
            }
            reads.Add(new(row.Permissions, row.AnyOf, null, row.Companies?.ToHashSet()) { AlsoRequires = row.Modules, Recheck = check });
        }
        return reads;
    }

    private sealed record StoredRead(IReadOnlyList<string> Permissions, IReadOnlyList<string> AnyOf, IReadOnlyList<string> Modules,
        IReadOnlyList<Guid>? Companies, bool NeedsProof, AssistantReadProof? Proof);
}
