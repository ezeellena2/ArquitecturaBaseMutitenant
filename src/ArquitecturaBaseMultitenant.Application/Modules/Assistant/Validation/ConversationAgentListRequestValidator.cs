using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Validation;

internal sealed class ConversationAgentListRequestValidator : PagedRequestValidator<ConversationAgentListRequest>
{
    public ConversationAgentListRequestValidator() : base(ConversationAgentListRequest.SortFields)
    {
        RuleFor(request => request.Status).IsInEnum();
    }
}
