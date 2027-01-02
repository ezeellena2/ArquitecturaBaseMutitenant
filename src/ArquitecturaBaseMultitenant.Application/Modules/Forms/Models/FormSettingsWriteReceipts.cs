using ArquitecturaBaseMultitenant.Application.Models.Idempotency;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Confirma el efecto original sin atribuirle la versión ni los valores de una edición posterior.</summary>
public static class FormSettingsWriteReceipts
{
    public const string ReferenceKind = "action.forms.settings";

    public static IdempotentReplayResponse Saved(Guid tenantId) =>
        IdempotentReplayResponse.Json(ReferenceKind, tenantId, 200, new { saved = true });
}
