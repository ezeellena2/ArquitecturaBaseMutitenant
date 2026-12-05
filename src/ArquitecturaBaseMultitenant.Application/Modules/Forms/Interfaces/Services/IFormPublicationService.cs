using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>
/// Comprobación sin escrituras, inicio idempotente, consulta, resolución manual («Salió»/«No salió»), descarte y fases durables de
/// publicación de un formulario en el canal estructurado (E14, §6.4 y B5).
/// </summary>
public interface IFormPublicationService
{
    Task<Result<PublicationCheckResponse>> CheckAsync(Guid formId, CancellationToken cancellationToken);

    Task<Result<FormPublicationAcceptedResponse>> CreateAsync(CreateFormPublicationRequest request, CancellationToken cancellationToken);

    Task<Result<FormPublicationResponse>> GetAsync(Guid formId, Guid publicationId, CancellationToken cancellationToken);

    Task<Result<FormPublicationResponse>> CheckPublicationAsync(Guid formId, Guid publicationId, CancellationToken cancellationToken);

    Task<Result<FormPublicationResponse>> ResolveAsync(ResolveFormPublicationRequest request, CancellationToken cancellationToken);

    Task<Result<FormPublicationResponse>> DiscardAsync(Guid formId, Guid publicationId, CancellationToken cancellationToken);

    Task<Result<FormPublicationExecution?>> ClaimAsync(Guid publicationId, CancellationToken cancellationToken);

    /// <summary>Renueva el lease tomado por <see cref="ClaimAsync"/>; <c>null</c> si otra copia la retomó.</summary>
    Task<Result<DateTime?>> RenewLeaseAsync(Guid publicationId, DateTime leaseExpiresAtUtc, CancellationToken cancellationToken);

    Task<Result> CompleteAsync(Guid publicationId, StructuredPublicationResult outcome, CancellationToken cancellationToken);

    Task<Result> RecoverAsync(Guid publicationId, CancellationToken cancellationToken);
}
