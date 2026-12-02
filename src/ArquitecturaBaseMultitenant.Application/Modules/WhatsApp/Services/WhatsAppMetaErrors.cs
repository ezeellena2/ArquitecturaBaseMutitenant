using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Reconoce errores de credencial o de pago devueltos por Graph API sin acoplarse al transporte HTTP.</summary>
internal static class WhatsAppMetaErrors
{
    internal static bool IsTokenInvalid(Error error) =>
        error.Code == WhatsAppErrors.NumberMetaRejectedCode
        && error.Metadata?.TryGetValue("metaCode", out var code) == true
        && code is string text
        && text is "0" or "190" or "401";
}
