using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Una fuente de acciones que también devuelve el pedido validado para que un adaptador de MCP lo guarde.</summary>
public interface IAssistantActionSaveSource : IAssistantActionSource
{
    Task<Result<AssistantActionSaveRequest>> ValidateAsync(AssistantActionResolution resolution, uint? expectedVersion,
        CancellationToken cancellationToken);
}

/// <summary>Una fuente que prepara el mismo pedido durante la validación del chat y el guardado por MCP.</summary>
internal interface IAssistantActionPreparationSource : IAssistantActionSaveSource
{
    async Task<Result> IAssistantActionSource.ValidateAsync(AssistantActionResolution resolution, CancellationToken cancellationToken) =>
        await PrepareSaveAsync(resolution, null, writing: false, cancellationToken);

    Task<Result<AssistantActionSaveRequest>> IAssistantActionSaveSource.ValidateAsync(AssistantActionResolution resolution, uint? expectedVersion,
        CancellationToken cancellationToken) => PrepareSaveAsync(resolution, expectedVersion, writing: true, cancellationToken);

    protected Task<Result<AssistantActionSaveRequest>> PrepareSaveAsync(AssistantActionResolution resolution, uint? expectedVersion, bool writing,
        CancellationToken cancellationToken);
}

/// <summary>Una fuente de acciones que resuelve un destino sin pedir campos ni presentar opciones.</summary>
internal interface IAssistantActionWithoutFieldsSource : IAssistantActionPreparationSource
{
    Task<Result<PagedResult<AssistantActionChoiceRow>>> IAssistantActionSource.ListChoicesAsync(AssistantActionChoiceRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure<PagedResult<AssistantActionChoiceRow>>(AssistantActionInputs.Invalid(request.Field, ValidationError.ErrorCode)));

    Task<Result<IReadOnlyList<AssistantActionField>>> IAssistantActionSource.ReadTargetFieldsAsync(AssistantActionDefinition action,
        string target, CancellationToken cancellationToken) => Task.FromResult(Result.Success<IReadOnlyList<AssistantActionField>>([]));
}

/// <summary>El mismo pedido de la ruta HTTP y la empresa a la que aplica, cuando la acción resuelve una.</summary>
public sealed record AssistantActionSaveRequest(object Request, Guid? CompanyId = null);
