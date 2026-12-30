using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;

/// <summary>Reserva en ambos idiomas el espacio de la aclaración que acompaña la reapertura.</summary>
internal sealed class HelpdeskConfirmationRequestValidator : AbstractValidator<HelpdeskConfirmationRequest>
{
    public HelpdeskConfirmationRequestValidator()
    {
        RuleFor(x => x.Resolution).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        RuleFor(x => x.Fixed).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(x => x.Text).MaxLength(TextLimits.LongText - 15);
        RuleFor(x => x.Text).Required().When(x => x.Fixed == false);
    }
}

/// <summary>El comentario no puede quedar vacío ni exceder el límite de texto largo.</summary>
internal sealed class HelpdeskReplyRequestValidator : AbstractValidator<HelpdeskReplyRequest>
{
    public HelpdeskReplyRequestValidator() => RuleFor(x => x.Text).Required().LongText();
}
