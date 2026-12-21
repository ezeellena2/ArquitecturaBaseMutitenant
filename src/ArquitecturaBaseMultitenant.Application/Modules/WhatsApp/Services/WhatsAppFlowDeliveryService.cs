using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Revalida el pedido, Omitir y el Flow bajo el mismo bloqueo que usa la recepción de ubicaciones y contactos.</summary>
internal sealed class WhatsAppFlowDeliveryService(IWhatsAppFlowSessionReader reader, IWhatsAppFlowSessionRepository sessions,
    ITenantReader organizations, IPlatformTenantFeatureAvailability features, IActiveMemberPhoneReader members,
    WhatsAppAttendancePolicy attendance, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppFlowDeliveryService> logger)
    : IWhatsAppFlowDeliveryService
{
    public Task<Result<bool>> CheckAsync(Guid outboxMessageId, WhatsAppOutboundMessage message, Guid? skipSessionId, CancellationToken ct) =>
        OperationLog.RunQuietAsync<bool>(logger, clock, "CheckWhatsAppFlowDelivery", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async token =>
            {
                var location = message.LocationRequest || skipSessionId is not null;
                var kind = location ? WhatsAppChatMessageKind.LocationRequest : WhatsAppChatMessageKind.Form;
                if (message.ChannelId is not { } channel ||
                    await reader.FindDispatchSessionIdAsync(outboxMessageId, channel, message.To, kind, skipSessionId, token) is not { } id ||
                    await sessions.GetForUpdateAsync(id, token) is not
                    {
                        State: WhatsAppFlowSessionState.Pending,
                        ResponseMessageId: null, ReplacedBySessionId: null
                    } session ||
                    location != (session.LocationState == WhatsAppFlowLocationState.Requested))
                    return false;

                if (await IsAuthorizedAsync(session, message.To, token)) return true;
                // Un rechazo definitivo no debe dejar una oferta que se pueda reemitir al recuperar el permiso.
                session.RejectDispatch();
                return false;
            }, CommitPolicy.OnSuccess, ct));

    private async Task<bool> IsAuthorizedAsync(WhatsAppFlowSession session, string waId, CancellationToken ct)
    {
        var tenant = session.TenantId;
        if (await organizations.FindByIdAsync(tenant, ct) is not { Kind: TenantKind.Business, Status: TenantStatus.Active }
            || !await features.IsBusinessModuleEnabledAsync(tenant, WhatsAppFeature.Key, ct)
            || !await features.IsBusinessModuleEnabledAsync(tenant, "forms", ct)) return false;

        if (session.Inbox == WhatsAppInbox.Internal)
        {
            var phone = PhoneNumber.Create(waId);
            if (phone.IsFailure || session.RecipientUserId is not { } recipient
                || await members.FindMemberUserIdAsync(phone.Value, ct) != recipient) return false;
        }

        // La baja del emisor también borra su identificador, pero nunca convierte una oferta manual en automática.
        return session.SentByAssistant
            ? await features.IsBusinessModuleEnabledAsync(tenant, "assistant", ct)
            : session.SentByUserId is { } user && await attendance.CanAttendAsync(user, session.Inbox, ct);
    }
}
