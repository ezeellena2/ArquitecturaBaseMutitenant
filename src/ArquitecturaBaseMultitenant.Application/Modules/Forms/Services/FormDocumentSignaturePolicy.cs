using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentSignaturePolicy(ITenantContext tenant, IPrivacyKeyHasher hashes)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal string? Sign(Guid definitionId, FormReading reading, IEnumerable<StructuredCapturedValue> values)
    {
        if (reading.DuplicateFieldIds.Count == 0) return null;
        var keys = values.Where(value => reading.DuplicateFieldIds.Contains(value.FieldId))
            .OrderBy(value => value.FieldId)
            .Select(value => new { value.FieldId, Value = SignatureValue(value) })
            .ToArray();
        return keys.Length == reading.DuplicateFieldIds.Count && keys.All(key => key.Value is not null)
            ? hashes.ForFormDocumentSignature(tenant.RequiredTenantId, definitionId, JsonSerializer.Serialize(keys, Json)) : null;
    }

    private static string? SignatureValue(StructuredCapturedValue value) => value switch
    {
        { Choices: { Count: 1 } choices } => choices[0].ChoiceId.ToString("D"),
        { Email: { } email } => email.Value,
        _ => FormDocumentValuePolicy.Canonical(value),
    };
}
