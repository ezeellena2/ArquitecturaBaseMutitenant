using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Validation;

internal sealed class ConnectPlatformWhatsAppNumberRequestValidator : AbstractValidator<ConnectPlatformWhatsAppNumberRequest>
{
    public ConnectPlatformWhatsAppNumberRequestValidator()
    {
        this.NumberToConnect(request => request.Code, request => request.PhoneNumberId, request => request.WabaId, request => request.Coexistence,
            request => request.ExpectedChannelId, request => request.SelectionToken, request => request.SelectedPhoneNumberId);
    }
}
