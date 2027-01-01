using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Validation;

internal sealed class UpdatePlatformWhatsAppBotRequestValidator : AbstractValidator<UpdatePlatformWhatsAppBotRequest>
{
    public UpdatePlatformWhatsAppBotRequestValidator(ITimeZoneCatalog timeZones)
    {
        this.BotSetup(request => request.Welcome, request => request.OutOfHours, request => request.Schedule, request => request.Menu,
            request => request.Version, timeZones, platform: true);
    }
}
