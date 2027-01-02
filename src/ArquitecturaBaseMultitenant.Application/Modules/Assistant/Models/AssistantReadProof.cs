using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Home;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>
/// Identifica una lectura y resume lo que trajo. Un pendiente se compara fila por fila: pueden aparecer otros, pero los que se
/// nombraron tienen que seguir a la vista. Lo demás se compara entero.
/// </summary>
internal sealed record AssistantReadProof(string Key, int Version, JsonElement Arguments, string? Digest, IReadOnlyList<string> Pending)
{
    internal static AssistantReadProof? Of(ReadCapability capability, JsonElement arguments, CapabilityAssistantProjection? projection) =>
        projection is null || projection.Recheck is null && projection.PendingItems.Count == 0 ? null
            : new(capability.Key, capability.Version, arguments.Clone(), projection.Recheck is null ? null : DigestOf(projection),
                [.. projection.PendingItems.Select(DigestOf)]);

    internal bool Matches(CapabilityData current) => current.AssistantProjection is { } projection
        && (Digest is null || Digest == DigestOf(projection))
        && Pending.All(projection.PendingItems.Select(DigestOf).ToHashSet(StringComparer.Ordinal).Contains);

    private static string DigestOf(CapabilityAssistantProjection projection) =>
        Hash(AssistantProviderJson.Serialize(projection.Data) + JsonSerializer.Serialize(projection.Subjects, AssistantProviderJson.Options));

    private static string DigestOf(PendingItem item) => Hash(JsonSerializer.Serialize(item, AssistantProviderJson.Options));

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
