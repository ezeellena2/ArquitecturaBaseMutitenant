using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Sincroniza con Meta las plantillas de las cuentas de una organización (<paramref name="TenantId"/> con valor) o de
/// Plataforma (<c>null</c>): al conectar un número y al abrir la pantalla de plantillas (KAN-703).
/// </summary>
public sealed record SyncWhatsAppTemplates(Guid? TenantId) : IQueuedMessage;
