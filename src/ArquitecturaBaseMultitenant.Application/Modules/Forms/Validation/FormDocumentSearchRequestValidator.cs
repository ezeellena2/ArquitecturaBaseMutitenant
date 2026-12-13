using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class FormDocumentSearchRequestValidator : PagedRequestValidator<FormDocumentSearchRequest>
{
    public FormDocumentSearchRequestValidator() : base(FormDocumentSearchRequest.SortableFields)
    {
        RuleFor(request => request.Form).NotEqual(Guid.Empty).WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.SenderKind).IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleForEach(request => request.States).IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.Senders).Must(senders => senders.Count <= FormLimits.MaxRecordFilterValues)
            .WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.Companies).Must(companies => companies.Count <= FormLimits.MaxRecordFilterValues)
            .WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}

internal sealed class FormDocumentSenderOptionsRequestValidator : PagedRequestValidator<FormDocumentSenderOptionsRequest>
{
    public FormDocumentSenderOptionsRequestValidator() : base([]) { }
}
