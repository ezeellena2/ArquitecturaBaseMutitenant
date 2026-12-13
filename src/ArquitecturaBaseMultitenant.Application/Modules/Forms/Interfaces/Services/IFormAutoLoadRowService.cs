using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

internal interface IFormAutoLoadRowService
{
    Task<Result<bool>> TryLoadAsync(AutoLoadFormDocument message, CancellationToken ct);
}
