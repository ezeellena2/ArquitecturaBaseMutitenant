using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;

/// <summary>Aplica el mismo máximo del alta y el mínimo de búsqueda a un título normalizado.</summary>
internal sealed class HelpdeskSimilarRequestValidator : AbstractValidator<HelpdeskSimilarRequest>
{
    public HelpdeskSimilarRequestValidator()
    {
        RuleFor(x => x.Title).Required().MaxLength(HelpdeskRequest.TitleMaxLength);
        RuleFor(x => x.Title).Must(title => string.IsNullOrEmpty(title) || title.Length >= HelpdeskSimilarRequest.MinimumTitleLength)
            .WithMessage(_ => HelpdeskTexts.Get("Helpdesk.ShortTitle", CultureInfo.CurrentUICulture));
    }
}

/// <summary>La versión corresponde a la ficha que se mostró, el comentario es opcional.</summary>
internal sealed class HelpdeskJoinRequestValidator : AbstractValidator<HelpdeskJoinRequest>
{
    public HelpdeskJoinRequestValidator()
    {
        RuleFor(x => x.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(x => x.Text).LongText();
    }
}
