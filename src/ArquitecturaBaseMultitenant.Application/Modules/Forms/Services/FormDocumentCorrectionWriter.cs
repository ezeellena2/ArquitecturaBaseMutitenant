using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Guarda los ejemplos humanos en la transacción que confirma el documento.</summary>
internal sealed class FormDocumentCorrectionWriter(IFormDocumentCorrectionRepository corrections)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal void Add(FormDocument document, StructuredCapturedValue? proposed, StructuredCapturedValue? confirmed)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document is not
            {
                State: FormDocumentState.Confirmed, DefinitionId: { } definitionId,
                ReviewedByUserId: { } reviewer, ReviewedAtUtc: { } reviewedAtUtc
            })
            throw new InvalidOperationException("A confirmed document with a human reviewer is required.");
        if ((proposed?.FieldId ?? confirmed?.FieldId) is not { } fieldId) return;
        if (proposed is not null && confirmed is not null && proposed.FieldId != confirmed.FieldId)
            throw new ArgumentException("A correction must refer to one field.", nameof(confirmed));
        if (proposed?.Location is not null || confirmed?.Location is not null) return;

        if (!SameValue(proposed, confirmed))
            corrections.Add(FormDocumentCorrection.Seal(document.Id, definitionId, fieldId,
                JsonOf(proposed), JsonOf(confirmed), reviewer, reviewedAtUtc));
    }

    private static bool SameValue(StructuredCapturedValue? left, StructuredCapturedValue? right)
    {
        if (left is null || right is null) return left is null && right is null;
        if (left.Choices is { Count: > 0 } && right.Choices is { Count: > 0 })
            return Choices(left).SequenceEqual(Choices(right));
        return (left.Email?.Value ?? left.Text?.Trim()) == (right.Email?.Value ?? right.Text?.Trim())
            && left.Number == right.Number && left.Date == right.Date && left.Bool == right.Bool
            && Choices(left).SequenceEqual(Choices(right));
    }

    private static IEnumerable<(Guid ChoiceId, Guid? CatalogId)> Choices(StructuredCapturedValue value)
    {
        return value.Choices?.OrderBy(choice => choice.ChoiceId).Select(choice => (choice.ChoiceId, choice.CatalogId)) ?? [];
    }

    private static string? JsonOf(StructuredCapturedValue? value)
    {
        if (value is null) return null;
        var ordered = value.Choices is { } choices ? value with { Choices = [.. choices.OrderBy(choice => choice.ChoiceId)] } : value;
        return JsonSerializer.Serialize(ordered.Email is { } email ? ordered with { Text = email.Value, Email = null } : ordered, Json);
    }
}
