using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Moneda de Plataforma incluso antes de fijar importes. Sin ambos topes no se clasifica.</summary>
public sealed record HelpdeskClassificationSettingsRow(CurrencyCode Currency, Money? Daily, Money? Monthly);
