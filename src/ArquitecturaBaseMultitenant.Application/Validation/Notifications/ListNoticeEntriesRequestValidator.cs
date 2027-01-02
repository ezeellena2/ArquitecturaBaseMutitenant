using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Notifications;

/// <summary>El rango va en UTC y el texto tiene el largo de toda búsqueda. Un tipo desconocido no encuentra nada.</summary>
internal sealed class ListNoticeEntriesRequestValidator : CursorRequestValidator<ListNoticeEntriesRequest>
{
    public ListNoticeEntriesRequestValidator()
    {
        RuleFor(request => request.Search).MaxLength(ListNoticeEntriesRequest.SearchMaxLength);
        RuleFor(request => request.Kind).MaxLength(TextLimits.NotificationId);
        RuleFor(request => request.State).Must(state => state is null || Enum.IsDefined(state.Value)).WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.FromUtc).Must(IsUtc).WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.ToUtc).Must(IsUtc).WithMessage(_ => ValidationTexts.Required)
            .Must((request, to) => to is null || request.FromUtc is null || request.FromUtc < to).WithMessage(_ => ValidationTexts.Required);
    }

    private static bool IsUtc(DateTime? value) => value is null || value.Value.Kind == DateTimeKind.Utc;
}
