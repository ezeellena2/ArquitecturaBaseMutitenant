using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using FluentValidation;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Validation;

internal sealed class UpdatePlatformAssistantSettingsRequestValidator : AbstractValidator<UpdatePlatformAssistantSettingsRequest>
{
    public UpdatePlatformAssistantSettingsRequestValidator()
    {
        RuleFor(request => request.DefaultModelId).Must(value => value is not null && value != Guid.Empty).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.Required"));
        RuleFor(request => request.AllowedModelIds).Must(values => values is not null && values.All(value => value != Guid.Empty) && values.Distinct().Count() == values.Count).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.IdsInvalid"));
        RuleFor(request => request.Effort).Must(value => value is not null && Enum.IsDefined(value.Value)).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.SelectionInvalid"));
        RuleFor(request => request.DailyMessageLimit).Must(value => value is >= 1).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        RuleFor(request => request.MonthlyOrganizationBudget).Must(AssistantContractPolicy.IsValidBudget).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.PriceInvalid"));
        RuleFor(request => request.MonthlyPersonalBudget).Must(value => value is null || AssistantContractPolicy.IsValidBudget(value)).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.PriceInvalid"));
        RuleFor(request => request.PersonalEnabled).NotNull().WithMessage(_ => AssistantTexts.Get("Assistant.Validation.Required"));
        RuleFor(request => request.RetentionDays).Must(value => value is >= 1 and <= AssistantFeature.MaxRetentionDays).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        RuleFor(request => request.MaxReplyLength).InclusiveBetween(AssistantAgentLimits.MinReplyLength, AssistantAgentLimits.MaxReplyLength)
            .WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        RuleFor(request => request.MaxRepliesPerDay).InclusiveBetween(AssistantAgentLimits.MinCount, AssistantAgentLimits.MaxCount)
            .WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        RuleFor(request => request.MaxFormOffersPerDay).InclusiveBetween(AssistantAgentLimits.MinCount, AssistantAgentLimits.MaxCount)
            .WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        RuleFor(request => request.MaxConcurrentTurnsPerOrganization).InclusiveBetween(AssistantTurnPlaces.Minimum, AssistantTurnPlaces.MaxPerOrganization)
            .WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        RuleFor(request => request.MaxConcurrentPlatformKeyTurns).InclusiveBetween(AssistantTurnPlaces.Minimum, AssistantTurnPlaces.MaxPlatformKey)
            .WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        this.KeyAndVersion(request => request.KeyAction, request => request.ApiKey, request => request.Version);
    }
}
