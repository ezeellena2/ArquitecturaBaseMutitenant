using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Services.Identity;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>Antes de cada envío verifica que el correo siga correspondiendo al dueño original y que pueda entrar.</summary>
internal sealed class DataExportDeliveryPolicy(IDataExportNoticeReader notices, IUserRepository users, ILoginMethodReader methods,
    LoginMethodAvailabilityPolicy availability, TimeProvider clock) : IEmailDispatchPolicy
{
    public string Key => AccountNotice.DataExportReady.PolicyKey;

    public async Task<bool> AllowsAsync(Guid messageId, Guid? organizationId, string destination, CancellationToken ct)
    {
        if (organizationId is not null
            || await notices.FindOwnerAsync(messageId, clock.GetUtcNow().UtcDateTime, ct) is not { } owner
            || await users.GetByIdAsync(owner, ct) is not { Status: UserStatus.Active, IsPlatformOperator: false, DeletionScheduledForUtc: null })
            return false;

        var current = await availability.FindExportEmailAsync(owner, await methods.ListByUserIdAsync(owner, ct), ct);
        return current is not null && string.Equals(destination,
            current.Type == LoginMethodType.Google ? current.ContactEmail?.Value : current.Value, StringComparison.Ordinal);
    }
}
