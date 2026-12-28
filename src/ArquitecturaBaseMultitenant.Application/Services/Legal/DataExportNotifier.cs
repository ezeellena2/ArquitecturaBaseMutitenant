using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Services.Identity;
using ArquitecturaBaseMultitenant.Domain.Authentication;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>Usa el mismo correo que muestra Mi cuenta y deja un único aviso en la transacción que confirma el archivo.</summary>
internal sealed class DataExportNotifier(ILoginMethodReader reader, ILoginMethodRepository methods,
    LoginMethodAvailabilityPolicy availability, AccountNoticeIssuer notices, IPublicOrigin origin)
{
    internal async Task<LoginMethod?> FindRecipientAsync(Guid userId, CancellationToken ct)
    {
        var recipient = await availability.FindExportEmailAsync(userId, await reader.ListByUserIdAsync(userId, ct), ct);
        return recipient is null ? null : await methods.GetByIdForUserAsync(userId, recipient.Id, ct);
    }

    internal Task ReadyAsync(UserAccountRow account, LoginMethod verifiedEmail, Guid exportId, DateTime expiresAtUtc,
        CancellationToken ct)
    {
        if (verifiedEmail.UserId != account.Id || verifiedEmail.VerifiedAtUtc is null
            || verifiedEmail.Type != LoginMethodType.Email && verifiedEmail is not { Type: LoginMethodType.Google, ContactEmail: not null })
            throw Invariant.Broken("Expected a verified email for the export owner.");

        var url = origin.Absolute($"{ReturnUrls.AccountPath}?dataExport={exportId:D}");
        var notice = new AccountNotice.DataExportReady(expiresAtUtc, account.TimeZoneId, url) { RecipientName = account.DisplayName };
        return notices.EnqueueAsync(account.Id, [verifiedEmail], notice, account.Culture, principalOnly: false, ct);
    }
}
