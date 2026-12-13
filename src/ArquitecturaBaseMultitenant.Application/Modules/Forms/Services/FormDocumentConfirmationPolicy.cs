using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentConfirmationPolicy(IFormDocumentRepository documents, FormDocumentSignaturePolicy signatures)
{
    internal Result<string?> Sign(FormVersion version, FormReading reading, StructuredRecordCapture capture, string channel)
    {
        Guid[] original = reading.AttachmentFieldId is { } field ? [field] : [];
        var plan = FormRecordLogicPolicy.Prepare(version.ReadQuestions(), capture, channel, original);
        if (plan.IsFailure) return plan.Error;
        foreach (var rule in reading.Fields)
        {
            if (!plan.Value.Values.TryGetValue(rule.FieldId, out var value)) continue;
            var canonical = FormDocumentValuePolicy.Canonical(value);
            if (rule.Validations.Any(validation => !IsValid(validation, value, canonical)))
                return channel == FormRecord.WebChannel
                    ? FormEntryErrors.At($"questions.{rule.FieldId:D}", FormRecordErrors.InvalidResponse)
                    : FormRecordErrors.InvalidResponse;
        }
        return signatures.Sign(version.DefinitionId, reading, plan.Value.Values.Values);
    }

    internal async Task<FormDocument?> LockAsync(FormDocument document, string? signature, CancellationToken ct)
    {
        // La lectura también toma hash y firmas antes de bloquear la fila.
        if (document.Sha256 is { } hash) await documents.LockHashAsync(hash, ct);
        if (signature is not null) await documents.LockSignaturesAsync([signature], ct);
        return await documents.GetForUpdateAsync(document.Id, ct);
    }

    private static bool IsValid(FormFixedValidation rule, StructuredCapturedValue value, string? canonical) => rule switch
    {
        FormFixedValidation.Amount => value.Number is not null,
        FormFixedValidation.BankFromAccount => true, // Se comprueba con el nombre ya resuelto de la opción del catálogo.
        _ => FormFixedValidationPolicy.Evaluate(rule, canonical) == FormFixedValidationStatus.Valid,
    };
}
