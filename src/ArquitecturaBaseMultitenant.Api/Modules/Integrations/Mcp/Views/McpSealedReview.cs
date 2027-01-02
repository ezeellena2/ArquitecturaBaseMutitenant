using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;

/// <summary>
/// Lo que una persona vio, atado a quién, a qué acción y a qué destino. Viaja sellado: el servidor no guarda nada entre llamadas y
/// cualquier copia sigue. <c>Subject</c> nombra sobre qué es, como ya lo leyó la persona. El borrador sirve para corregir; el comprobante, para guardar una sola vez eso mismo.
/// </summary>
internal sealed record McpSealedReview(Guid TenantId, Guid CredentialId, string ActionKey, string? TargetKind, Guid? TargetId, uint? BaseVersion,
    Guid? CompanyId, IReadOnlyList<McpSealedReview.Value> Values, IReadOnlyList<AssistantActionReference> References,
    IReadOnlyList<AssistantActionInput> Inputs, IReadOnlyDictionary<string, string> Issues, Guid AttemptKey, DateTime ExpiresAtUtc,
    string Culture, string ContentHash, string? Subject)
{
    /// <summary>Un dato resuelto. <c>HasResolved</c> distingue «sin resolver» de «resuelto en nada», que en JSON son iguales.</summary>
    internal sealed record Value(string Field, JsonElement Written, bool HasResolved, JsonElement Resolved, string? Doubt);

    private static readonly JsonElement Nothing = JsonSerializer.SerializeToElement<object?>(null);

    internal bool IsReady => Issues.Count == 0;

    internal static IReadOnlyList<Value> Seal(IReadOnlyList<AssistantActionResolvedValue> values) =>
        [.. values.Select(value => new Value(value.Field, value.Written, value.Resolved.HasValue, value.Resolved ?? Nothing, value.Doubt))];

    internal AssistantActionResolution ToResolution(AssistantActionDefinition action) => new(action, TargetId, BaseVersion,
        [.. Values.Select(value => new AssistantActionResolvedValue(value.Field, value.Written, value.HasResolved ? value.Resolved : null, value.Doubt))])
    {
        CompanyId = CompanyId,
        References = References,
    };
}
