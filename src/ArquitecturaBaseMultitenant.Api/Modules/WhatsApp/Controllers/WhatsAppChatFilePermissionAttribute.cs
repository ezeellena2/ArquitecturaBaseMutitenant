using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;

internal sealed class WhatsAppChatFilePermissionAttribute : PermissionResourceNotFoundAttribute
{
    public override Error Error => WhatsAppErrors.ChatFileNotFound;
}
