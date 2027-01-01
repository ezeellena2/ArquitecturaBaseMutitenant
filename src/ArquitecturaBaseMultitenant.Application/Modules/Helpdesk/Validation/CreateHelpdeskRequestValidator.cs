using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;

/// <summary>Valida los campos del pedido antes de procesar adjuntos o tomar el bloqueo de la persona.</summary>
internal sealed class CreateHelpdeskRequestValidator : AbstractValidator<CreateHelpdeskRequest>
{
    public CreateHelpdeskRequestValidator()
    {
        RuleFor(request => request.Type).NotNull().WithMessage(_ => ValidationTexts.Required)
            .IsInEnum().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Title).Required().MaxLength(HelpdeskRequest.TitleMaxLength);
        RuleFor(request => request.Description).Required().LongText();
        RuleFor(request => request.VideoGrantId).Must((request, grant) => grant != Guid.Empty
            && (request.VideoGrantCount is null || request.VideoGrantCount == (grant.HasValue ? 1 : 0)))
            .WithMessage(_ => ErrorTexts.Get(RequestErrors.InvalidRequestCode));
        RuleFor(request => request.Visibility).NotNull().WithMessage(_ => ValidationTexts.Required)
            .IsInEnum().WithMessage(_ => ValidationTexts.Required);
    }
}
