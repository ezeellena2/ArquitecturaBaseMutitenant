using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

/// <summary>Rechaza criterios ambiguos y limita los valores recibidos antes de eliminar repeticiones.</summary>
internal sealed class FormDocumentSearchRequestValidator : PagedRequestValidator<FormDocumentSearchRequest>
{
    public FormDocumentSearchRequestValidator() : base(FormDocumentSearchRequest.SortableFields)
    {
        RuleFor(request => request.Form).NotEqual(Guid.Empty).WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.Forms)
            .Must((request, forms) => forms is null || (request.Form is null
                && forms.Count <= FormLimits.MaxRecordFilterValues && !forms.Contains(Guid.Empty)))
            .WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.SenderKind).IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleForEach(request => request.States).IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.Senders).Must(senders => senders.Count <= FormLimits.MaxRecordFilterValues)
            .WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.Companies).Must(companies => companies.Count <= FormLimits.MaxRecordFilterValues)
            .WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}

/// <summary>Limita la búsqueda de remitentes a páginas válidas sin aceptar órdenes ajenos al selector.</summary>
internal sealed class FormDocumentSenderOptionsRequestValidator : PagedRequestValidator<FormDocumentSenderOptionsRequest>
{
    public FormDocumentSenderOptionsRequestValidator() : base([]) { }
}
