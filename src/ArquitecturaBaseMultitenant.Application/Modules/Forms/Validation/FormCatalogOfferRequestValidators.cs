using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

/// <summary>
/// «Como si lo recibiera» (E16): hasta <see cref="FormRecipientFilterLimits.MaxFilters"/> filtros, el <c>maxItems</c> del contrato.
/// La forma de cada filtro, el catálogo, la persona de ejemplo y la presentación los decide el armado de la vista previa.
/// </summary>
internal sealed class FormCatalogOfferPreviewRequestValidator : AbstractValidator<FormCatalogOfferPreviewRequest>
{
    public FormCatalogOfferPreviewRequestValidator() =>
        RuleFor(request => request.Filters).Must(filters => filters is null || filters.Count <= FormRecipientFilterLimits.MaxFilters)
            .WithMessage(_ => FormCatalogInputRules.TooMany);
}

/// <summary>El máximo por persona (E16): el mismo tope de filtros; la forma de cada uno la decide el armado del máximo.</summary>
internal sealed class FormCatalogOfferMaximumsRequestValidator : AbstractValidator<FormCatalogOfferMaximumsRequest>
{
    public FormCatalogOfferMaximumsRequestValidator() =>
        RuleFor(request => request.Filters).Must(filters => filters is null || filters.Count <= FormRecipientFilterLimits.MaxFilters)
            .WithMessage(_ => FormCatalogInputRules.TooMany);
}
