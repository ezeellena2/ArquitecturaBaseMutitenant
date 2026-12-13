using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Intenta guardar una sola respuesta. El llamador ofrece el formulario si el documento no se pudo cargar solo.</summary>
internal sealed class FormAutoLoadRowService(FormAutoLoadGuard guard, FormAutoLoadWriter writer, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<FormAutoLoadRowService> logger) : IFormAutoLoadRowService
{
    public Task<Result<bool>> TryLoadAsync(AutoLoadFormDocument message, CancellationToken ct) =>
        OperationLog.RunAsync<bool>(logger, clock, "AutoLoadFormDocumentRow", async () =>
        {
            var candidate = await guard.FindAsync(message, ct);
            if (candidate is null) return false;
            return await unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async token =>
            {
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                var current = await guard.LockAndVerifyAsync(message, candidate, nowUtc, token);
                if (current is null) return false;
                var saved = await writer.WriteAsync(current, nowUtc, token);
                return saved.IsSuccess ? true : saved.Error;
            }, CommitPolicy.OnSuccess, ct);
        });
}
