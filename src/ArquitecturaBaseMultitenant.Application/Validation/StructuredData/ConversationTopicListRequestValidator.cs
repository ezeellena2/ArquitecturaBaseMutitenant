using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.StructuredData;

public sealed class ConversationTopicListRequestValidator : PagedRequestValidator<ConversationTopicListRequest>
{
    public ConversationTopicListRequestValidator() : base(ConversationTopicListRequest.SortFields)
    {
        RuleFor(request => request.Status).Must(value => string.IsNullOrWhiteSpace(value) ||
            ConversationTopicListRequest.FilterValues.Contains(value, StringComparer.OrdinalIgnoreCase))
            .WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}
