using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;

/// <summary>Un campo omitido no desactiva una preferencia ni reemplaza la versión.</summary>
internal sealed class UpdateHelpdeskNoticePreferencesRequestValidator : AbstractValidator<UpdateHelpdeskNoticePreferencesRequest>
{
    public UpdateHelpdeskNoticePreferencesRequestValidator()
    {
        RuleFor(x => x.Reply).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(x => x.Resolution).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(x => x.Reopening).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(x => x.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}

/// <summary>El pedido y las preferencias tienen versiones independientes.</summary>
internal sealed class MuteHelpdeskRequestValidator : AbstractValidator<MuteHelpdeskRequest>
{
    public MuteHelpdeskRequestValidator() =>
        RuleFor(x => x.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
}
