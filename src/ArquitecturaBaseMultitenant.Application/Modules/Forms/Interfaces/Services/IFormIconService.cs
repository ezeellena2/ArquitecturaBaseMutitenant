using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>Edita la marca visual sin publicar una revisión ni cambiar opciones.</summary>
public interface IFormIconService
{
    Task<Result<FormIconResponse>> ChangeFormAsync(ChangeFormIconRequest request, CancellationToken ct);
    Task<Result<FormIconResponse>> ChangeCatalogAsync(ChangeFormIconRequest request, CancellationToken ct);
}
