namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>
/// Guardado de ajustes personales del tablero por formulario (E15): reemplaza todo sin versión, hasta 100 claves entre
/// <c>hiddenCards</c> y <c>countBy</c> (<c>count</c> o <c>sum:&lt;fieldId&gt;</c>).
/// </summary>
public sealed record UpdateFormDashboardSettingsHttpRequest(
    IReadOnlyList<string>? HiddenCards,
    IReadOnlyDictionary<string, string>? CountBy)
{
    public override string ToString() => nameof(UpdateFormDashboardSettingsHttpRequest);
}
