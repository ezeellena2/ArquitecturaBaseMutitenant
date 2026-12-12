using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class FormTemplateListRequestValidator : PagedRequestValidator<FormTemplateListRequest>
{
    public FormTemplateListRequestValidator() : base(FormTemplateListRequest.SortableFields)
    {
        RuleFor(request => request.State).Must(state => string.IsNullOrEmpty(state) || string.Equals(state, "all", StringComparison.OrdinalIgnoreCase) ||
            Enum.GetNames<FormTemplateState>().Contains(state, StringComparer.OrdinalIgnoreCase))
            .WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}

internal sealed class FormTemplateCategoryListRequestValidator() : PagedRequestValidator<FormTemplateCategoryListRequest>([]);
internal sealed class FormTemplateVersionListRequestValidator : CursorRequestValidator<FormTemplateVersionListRequest>;
