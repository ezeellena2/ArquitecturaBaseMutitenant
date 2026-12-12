namespace ArquitecturaBaseMultitenant.Application.Models.Quotas;

/// <summary>Una ventana identificada por su clave estable, con inicio inclusivo y final exclusivo.</summary>
public readonly record struct WindowQuotaWindow(string Key, DateTime StartUtc, DateTime EndUtc);
