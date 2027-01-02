using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;

/// <summary>Acota búsqueda y página y exige instantes UTC con fin exclusivo, como en Auditoría.</summary>
internal sealed class HelpdeskRequestsQueryValidator : CursorRequestValidator<HelpdeskRequestsQuery>
{
    public HelpdeskRequestsQueryValidator()
    {
        RuleFor(x => x.Search).MaximumLength(PagedRequest.MaxSearchLength).WithMessage(_ => ValidationTexts.MaxLength);
        RuleFor(x => x.Type).IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(x => x.Status).Must(value => value is null or "Open" || Enum.IsDefined(typeof(HelpdeskRequestStatus), value))
            .WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(x => x.Statuses).Must((query, values) => values is null or { Count: 0 }
            || query.Status is null && values.Count <= Enum.GetValues<HelpdeskRequestStatus>().Length && values.All(Enum.IsDefined))
            .WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(x => x.CreatedFromUtc).Must(value => value is null or { Kind: DateTimeKind.Utc })
            .WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(x => x.CreatedToUtc).Must((query, value) => value is null || value.Value.Kind == DateTimeKind.Utc
            && (query.CreatedFromUtc is null || query.CreatedFromUtc < value)).WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(x => x.Sort).Must(value => value is null || HelpdeskRequestsQuery.SortableFields.Contains(
            value.StartsWith('-') ? value[1..] : value, StringComparer.Ordinal)).WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(x => x.RequestedByUserId).Must(value => value != Guid.Empty).WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}

/// <summary>La bandeja de Plataforma admite además organización, estado de entrega y orden por columna.</summary>
internal sealed class PlatformHelpdeskQueryValidator : AbstractValidator<PlatformHelpdeskQuery>
{
    public PlatformHelpdeskQueryValidator()
    {
        // Los parámetros HTTP son planos. La composición no cambia las claves de los errores.
        RuleFor(x => x.Filters).SetValidator(new HelpdeskRequestsQueryValidator()).OverridePropertyName(string.Empty);
        RuleFor(x => x.OrganizationId).Must(value => value != Guid.Empty).WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(x => x.DeliveryState).IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(x => x.Sort).Must(value => value is "title" or "-title" or "type" or "-type" or "status" or "-status"
            or "number" or "-number" or "code" or "-code" or "receivedAt" or "-receivedAt").WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}
