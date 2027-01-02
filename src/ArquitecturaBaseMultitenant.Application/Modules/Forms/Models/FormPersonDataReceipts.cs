using ArquitecturaBaseMultitenant.Application.Models.Idempotency;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Comprobantes de los datos de las personas. Nunca repiten el nombre del dato ni el valor de una persona.</summary>
public static class FormPersonDataReceipts
{
    public const string Created = "action.persondata.create";
    public const string Edited = "action.persondata.edit";
    public const string Values = "action.persondata.values";

    internal static IReadOnlyList<string> Kinds { get; } = [Created, Edited, Values];

    public static IdempotentReplayResponse Saved(string kind, Guid targetId) => kind == Created
        ? IdempotentReplayResponse.Json(kind, targetId, 201, new { id = targetId })
        : IdempotentReplayResponse.Json(kind, targetId, 200, new { saved = true });
}
