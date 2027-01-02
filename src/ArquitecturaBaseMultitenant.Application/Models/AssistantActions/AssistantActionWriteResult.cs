using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Models.AssistantActions;

/// <summary>Valor devuelto por el área y referencia técnica cuando el guardado admite repetición segura.</summary>
public sealed record AssistantActionWriteResult(object Value, IdempotentReference? Reference = null)
{
    /// <summary>La pantalla de lo que se acaba de guardar, sin el dominio. Sin ella, se ve desde la conversación.</summary>
    public string? Path { get; init; }

    public static Result<AssistantActionWriteResult> Of<T>(Result<T> result) where T : notnull =>
        result.IsFailure ? result.Error : new AssistantActionWriteResult(result.Value);

    public static AssistantActionWriteResult FromReceipt(IdempotentReplayResponse receipt) =>
        new(receipt.ResponseValue ?? throw new InvalidOperationException("An action write receipt requires a response."),
            receipt.Reference);
}
