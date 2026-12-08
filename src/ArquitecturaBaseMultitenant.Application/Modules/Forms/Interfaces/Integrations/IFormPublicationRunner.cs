namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;

/// <summary>
/// Ejecuta una publicación de Formularios (<c>platform.FormPublicationWorks</c>) fuera de toda UoW al hablar con el canal
/// estructurado, revalidando su actor, respetando el módulo <c>forms</c> y manteniendo el latido del lease (KAN-427, ADR 0076 §4).
/// </summary>
public interface IFormPublicationRunner
{
    Task RunAsync(Guid publicationId, CancellationToken ct);
}
