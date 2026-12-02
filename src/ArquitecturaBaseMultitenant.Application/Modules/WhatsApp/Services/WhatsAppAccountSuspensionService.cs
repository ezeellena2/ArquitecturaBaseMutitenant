using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Los chats que tenía tomados una cuenta suspendida por Plataforma vuelven a «Sin tomar» en su equipo, en las dos bandejas
/// (KAN-82): con el lock de la persona, el mismo que toman «Transferir» y <see cref="WhatsAppMemberAccessObserver"/>, y todos
/// en una lectura. Si el cliente esperaba respuesta, el chat vuelve a esperar desde su último mensaje. Bajo ese lock relee si la
/// cuenta sigue sin estar activa: un suelte que llega tarde, con la cuenta reactivada, no le saca lo que tomó después.
/// </summary>
internal sealed class WhatsAppAccountSuspensionService(IWhatsAppChatRepository chats, IUserStatusReader accounts, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<WhatsAppAccountSuspensionService> logger) : IWhatsAppAccountSuspensionService
{
    public Task<Result> ReleaseTakenChatsAsync(Guid userId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "ReleaseSuspendedAccountWhatsAppChats", () =>
            unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await chats.LockAssigneesAsync([userId], ct);
                if (await accounts.GetStatusAsync(userId, ct) == UserStatus.Active) return Result.Success();
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                foreach (var chat in await chats.ListTakenByAsync([userId], ct)) chat.Transfer(null, null, nowUtc);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken));
}
