using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRuleProposalService(FormRuleAccessGuard access, IFeatureService features, IFormReader forms,
    IStructuredRuleDrafter drafter, TimeProvider clock, ILogger<FormRuleProposalService> logger)
    : IFormRuleProposalService
{
    public Task<Result<FormRuleProposalResponse>> ProposeAsync(Guid formId, string? text, CancellationToken ct) =>
        OperationLog.RunAsync<FormRuleProposalResponse>(logger, clock, "ProposeFormRule", () => DraftAsync(formId, text, ct));

    private async Task<Result<FormRuleProposalResponse>> DraftAsync(Guid formId, string? text, CancellationToken ct)
    {
        if (text is { Length: > TextLimits.AssistantMessage } || TextNormalizer.Clean(text) is not { } description)
            return FieldErrors.On(FormRuleErrors.Invalid, "text");
        var before = await ReadFormAsync(formId, ct);
        if (before.IsFailure) return before.Error;
        var questions = await FormRuleQuestionsResolver.ReadAsync(forms, before.Value.Form, ct);
        var request = new StructuredRuleRequest(description, questions.Select(ToQuestion).ToArray())
        {
            Choices = questions.Where(question => question.CatalogId is null)
                .SelectMany(question => question.Options.Select(choice => new StructuredRuleChoice(question.FieldId, choice.ChoiceId, choice.Label)))
                .ToArray(),
        };

        var proposed = await drafter.DraftAsync(request, ct);
        if (proposed.IsFailure) return proposed.Error;
        var after = await ReadFormAsync(formId, ct);
        if (after.IsFailure) return after.Error;
        var currentQuestions = await FormRuleQuestionsResolver.ReadAsync(forms, after.Value.Form, ct);
        var rule = FormRuleProposalPolicy.Read(proposed.Value, currentQuestions);
        if (rule.IsFailure) return rule.Error;
        if (FormRulesPolicy.RequiresRecordRead([rule.Value]) && !await access.CanReadRecordsAsync(after.Value.UserId, ct))
            return FormRuleErrors.RecordsReadRequired;
        return new FormRuleProposalResponse(rule.Value);
    }

    private async Task<Result<(FormStoredDetailRow Form, Guid UserId)>> ReadFormAsync(Guid formId, CancellationToken ct)
    {
        var actor = await access.CheckAsync(ct);
        if (actor.IsFailure) return actor.Error;
        if (!await features.IsEnabledAsync("assistant", ct)
            || await forms.FindAsync(formId, ct) is not { DeactivatedAtUtc: null } form)
            return FormDefinitionErrors.NotFound;
        return (form, actor.Value);
    }

    private static StructuredOfferQuestion ToQuestion(FormDraftQuestion field) =>
        new(field.FieldId, field.Label,
            field.Type == FormQuestionType.Location ? StructuredQuestionType.Location : FormRecordCardBuilder.MapType(field.Type),
            field.Required);
}
