using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Agenda en la misma unidad de trabajo que reclama o renueva el lease de un turno del Asistente un mensaje de guardia en
/// Wolverine con espera igual a <see cref="AssistantOptions.LeaseDuration"/> (enmienda 2026-12-08 a ADR 0076, KAN-472).
/// Si el turno ya terminó al dispararse, el consumidor sale tras una única lectura por clave primaria.
/// </summary>
internal sealed class AssistantTurnLeaseIssuer(
    IMessageQueue messageQueue,
    IOptions<AssistantOptions> options)
{
    public Task ScheduleGuardAsync(Guid turnId, CancellationToken ct) =>
        messageQueue.SendAsync(new ExecuteAssistantTurn(turnId), options.Value.LeaseDuration, ct);
}
