using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;

/// <summary>
/// A esa hora una credencial de la organización entra en su última semana y hay que avisarle a quien la administra (trabajo 10). Lleva solo
/// la organización y la fecha: cuáles están por vencer se lee al consumirla.
/// </summary>
/// <param name="TenantId">La organización de la credencial.</param>
/// <param name="DueUtc">La hora en que toca avisar.</param>
public sealed record CheckIntegrationCredentialExpiries(Guid? TenantId, DateTime DueUtc) : IQueuedMessage;
