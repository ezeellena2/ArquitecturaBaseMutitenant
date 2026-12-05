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

    /// <summary>
    /// Reclama la publicación para una copia del worker. El reclamo se identifica por
    /// <see cref="FormPublicationExecution.LeaseExpiresAtUtc"/>, el testigo que después reciben la renovación y el cierre.
    /// </summary>
    Task<Result<FormPublicationExecution?>> ClaimAsync(Guid publicationId, CancellationToken cancellationToken);

    /// <summary>Renueva el lease tomado por <see cref="ClaimAsync"/>; <c>null</c> si otra copia la retomó.</summary>
    Task<Result<DateTime?>> RenewLeaseAsync(Guid publicationId, DateTime leaseExpiresAtUtc, CancellationToken cancellationToken);

    /// <summary>
    /// Aplica el resultado del canal si el reclamo sigue siendo de quien llama (<paramref name="leaseExpiresAtUtc"/>, el último vencimiento
    /// que renovó). Devuelve <c>false</c> sin tocar nada si otra copia la retomó, como <see cref="RenewLeaseAsync"/>; una publicación que
    /// una persona ya cerró conserva su cierre.
    /// </summary>
    Task<Result<bool>> CompleteAsync(Guid publicationId, DateTime leaseExpiresAtUtc, StructuredPublicationResult outcome,
        CancellationToken cancellationToken);

    Task<Result> RecoverAsync(Guid publicationId, CancellationToken cancellationToken);
}
