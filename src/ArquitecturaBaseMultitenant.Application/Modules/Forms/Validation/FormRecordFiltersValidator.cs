using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

/// <summary>
/// La forma de los filtros privados de respuestas (E15, §Contrato): la búsqueda hasta 100 caracteres y hasta 100 valores por lista,
/// con empresas por id o <c>"none"</c>, personas con su tipo e id, versiones positivas y un <c>preset</c> conocido. Lo que depende de
/// las columnas (las condiciones, el rango y el orden) lo decide <c>FormRecordFiltersPolicy</c>, con <c>Forms.RecordFilter.Invalid</c>.
/// Lo usan como hijo los pedidos de la planilla, los conteos, la navegación, el Excel y el tablero.
/// </summary>
internal sealed class FormRecordFiltersValidator : AbstractValidator<FormRecordFiltersInput>
{
    public FormRecordFiltersValidator()
    {
        RuleFor(filters => filters.Search)
            .MaximumLength(PagedRequest.MaxSearchLength).WithMessage(_ => ValidationTexts.MaxLength);
        RuleFor(filters => filters.Companies)
            .Must(companies => companies is null || (companies.Count <= FormLimits.MaxRecordFilterValues && companies.All(IsCompany)))
            .WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(filters => filters.Respondents)
            .Must(respondents => respondents is null || (respondents.Count <= FormLimits.MaxRecordFilterValues
                && respondents.All(respondent => respondent is { Kind: not null, Id: { } id } && id != Guid.Empty
                    && Enum.IsDefined(respondent.Kind.Value))))
            .WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(filters => filters.Versions)
            .Must(versions => versions is null || (versions.Count <= FormLimits.MaxRecordFilterValues && versions.All(number => number > 0)))
            .WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(filters => filters.Channel)
            .Must(channels => channels is null || (channels.Count <= FormRecord.Channels.Count && channels.All(FormRecord.Channels.Contains)))
            .WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(filters => filters.Received!.Preset)
            .IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid)
            .When(filters => filters.Received is not null);
    }

    private static bool IsCompany(string? company) =>
        string.Equals(company, FormRecordFiltersInput.WithoutCompany, StringComparison.Ordinal)
        || FormConditionOperators.TryParseId(company, out _);
}

/// <summary>Página, tamaño y orden admitido de la planilla, con sus filtros (E15, B4).</summary>
internal sealed class SearchFormRecordsRequestValidator : PagedRequestValidator<SearchFormRecordsRequest>
{
    public SearchFormRecordsRequestValidator() : base(SearchFormRecordsRequest.SortableFields)
    {
        RuleFor(request => request.Filters!).SetValidator(new FormRecordFiltersValidator()).When(request => request.Filters is not null);
    }
}

/// <summary>
/// Hasta 100 dimensiones de las facetas, con sus filtros (E15, B6). Qué dimensión existe lo decide <c>FormRecordFiltersPolicy</c> con
/// las columnas del formulario.
/// </summary>
internal sealed class FormRecordFacetsRequestValidator : AbstractValidator<FormRecordFacetsRequest>
{
    public FormRecordFacetsRequestValidator()
    {
        RuleFor(request => request.Dimensions)
            .Must(dimensions => dimensions is null || dimensions.Count <= FormLimits.MaxFacetDimensions)
            .WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.Filters!).SetValidator(new FormRecordFiltersValidator()).When(request => request.Filters is not null);
    }
}

/// <summary>Página y tamaño de las opciones de una dimensión, que no se ordenan por columnas, con sus filtros (E15, B6).</summary>
internal sealed class FormRecordFacetOptionsRequestValidator : PagedRequestValidator<FormRecordFacetOptionsRequest>
{
    public FormRecordFacetOptionsRequestValidator() : base([])
    {
        RuleFor(request => request.Dimension)
            .Must(dimension => !string.IsNullOrWhiteSpace(dimension)).WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Filters!).SetValidator(new FormRecordFiltersValidator()).When(request => request.Filters is not null);
    }
}

/// <summary>Un período conocido del tablero, con sus filtros (E15, B9): los mismos de la planilla, con las mismas claves de error.</summary>
internal sealed class FormDashboardRequestValidator : AbstractValidator<FormDashboardRequest>
{
    public FormDashboardRequestValidator()
    {
        RuleFor(request => request.Period)
            .IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.Filters!).SetValidator(new FormRecordFiltersValidator()).When(request => request.Filters is not null);
    }
}
