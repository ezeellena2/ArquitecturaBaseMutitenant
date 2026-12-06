namespace ArquitecturaBaseMultitenant.Application.Models.Profile;

/// <summary>La cuenta de quien pregunta como la lee el catálogo (<c>my_account</c>): su nombre y sus métodos de ingreso enmascarados.</summary>
public sealed record AccountLoginOverview(string? DisplayName, IReadOnlyList<AccountLoginOverviewMethod> Methods);

/// <summary>Un método de ingreso, enmascarado, con si está verificado y si hoy sirve para entrar.</summary>
public sealed record AccountLoginOverviewMethod(string Type, string MaskedValue, bool IsVerified, bool IsAvailable);
