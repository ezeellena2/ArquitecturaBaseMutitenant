using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>
/// Una fuente de cambios de Plataforma (ADR 0068, enmienda del 26/12/2026). Prepara y nunca arma el pedido que se guarda: a propósito
/// no es una <see cref="IAssistantActionSaveSource"/>, así ningún canal puede guardar por ella. El operador confirma en su pantalla,
/// con el motivo que escribe ahí y su segundo factor reciente. Sus campos no salen del destino ni ofrecen opciones.
/// </summary>
public interface IPlatformAssistantActionSource : IAssistantActionSource
{
    /// <summary>Solo el Asistente de la web: por WhatsApp y por MCP un operador no cambia nada.</summary>
    static CapabilityExposure WebOnly { get; } = CapabilityExposure.Platform
        .Without(CapabilityChannel.WhatsApp, "Un cambio de Plataforma se confirma en la web con el segundo factor del operador.")
        .Without(CapabilityChannel.Mcp, "Un cambio de Plataforma exige la conexión personal del operador y su segundo factor reciente.");

    Task<Result<PagedResult<AssistantActionChoiceRow>>> IAssistantActionSource.ListChoicesAsync(AssistantActionChoiceRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure<PagedResult<AssistantActionChoiceRow>>(AssistantActionInputs.Invalid(request.Field, ValidationError.ErrorCode)));

    Task<Result<IReadOnlyList<AssistantActionField>>> IAssistantActionSource.ReadTargetFieldsAsync(AssistantActionDefinition action,
        string target, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(ContractErrors.NotImplemented));
}
