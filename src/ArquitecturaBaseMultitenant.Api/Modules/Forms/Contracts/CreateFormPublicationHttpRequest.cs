namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>
/// Iniciar una publicación en WhatsApp con el <c>contentHash</c> que devolvió <c>publication-checks</c> (E14, §5 y T8), y
/// <c>reactivate</c> en <c>true</c> si ese chequeo dijo <c>reactivates</c>: ausente vale <c>false</c>, y si no coincide con la baja
/// del formulario, 409 <c>General.ConcurrencyConflict</c> (revisión de la E17).
/// </summary>
public sealed record CreateFormPublicationHttpRequest(string? ContentHash, bool? Reactivate);
