using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Validation;

internal sealed class RescheduleWhatsAppBroadcastRequestValidator : AbstractValidator<RescheduleWhatsAppBroadcastRequest>
{
    public RescheduleWhatsAppBroadcastRequestValidator()
    {
        RuleFor(request => request.Version).NotNull().WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.VersionRequired"));
        RuleFor(request => request.ScheduledAtUtc).Must(value => value is { Kind: DateTimeKind.Utc })
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.ScheduleInPast"));
        RuleFor(request => request.SendUntilUtc).Must(value => value is null || value.Value.Kind == DateTimeKind.Utc)
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Broadcast.InvalidWindow"));
    }
}
