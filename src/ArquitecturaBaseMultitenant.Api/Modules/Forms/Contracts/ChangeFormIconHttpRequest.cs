using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>El valor propuesto y el anterior deben ser explícitos. Un valor nuevo nulo quita el emoji.</summary>
public sealed record ChangeFormIconHttpRequest([property: JsonRequired] string? Icon, [property: JsonRequired] string? ExpectedIcon,
    [property: JsonRequired] uint Version);
