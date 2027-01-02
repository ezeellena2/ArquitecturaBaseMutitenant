using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Entra como la persona que tocó el botón, con sus permisos de este momento, y guarda con la misma clave que usaría la app. Guardar y
/// contestar son dos transacciones: si se corta en el medio, al repetirse encuentra el comprobante y contesta que ya está hecho.
/// </summary>
internal sealed class WhatsAppPersonActionService(IWhatsAppAssistantActionRepository actions, ILinkedAccountScope accounts,
    WhatsAppPersonActionWriter writer, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppPersonActionService> logger) : IWhatsAppPersonActionService
{
    /// <summary>Pasado este rato ya no se guarda sin preguntar: la persona pudo hacerlo por otro lado o haber cambiado de idea.</summary>
    private static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(10);

    public Task<Result> ConsumeAsync(SaveWhatsAppAssistantAction message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "SaveWhatsAppAssistantAction", async () =>
        {
            if (message.TenantId is null
                || await actions.FindPersonRowAsync(message.ChatId, WhatsAppPersonActionKind.Confirm, message.MessageId, ct) is not { ConsolidatedAtUtc: null } tap
                || WhatsAppPersonQuestionWriter.Read(tap) is not { TappedAtUtc: { } tappedAtUtc } details) return Result.Success();
            var late = clock.GetUtcNow().UtcDateTime - tappedAtUtc > MaxDelay;
            var answered = await accounts.RunForLinkedAccountAsync<WhatsAppLinkedActionRequester, WhatsAppPersonActionAnswer>(details.Grant.UserId,
                (requester, token) => requester.ConfirmAsync(details, late, token), ct);
            if (answered.IsFailure && answered.Error.Code == RequestErrors.InProgressCode)
                return await unitOfWork.ExecuteInTransactionAsync(token => writer.WaitAsync(message, token), CommitPolicy.OnSuccess, ct);
            // Su cuenta ya no puede entrar a la organización: no hay con quién guardar.
            var answer = answered.IsSuccess ? answered.Value : new WhatsAppPersonActionAnswer(WhatsAppPersonOutcome.NotAllowed);
            return await unitOfWork.ExecuteInTransactionAsync(token => writer.SettleAsync(message, answer, token), CommitPolicy.OnSuccess, ct);
        });
}
