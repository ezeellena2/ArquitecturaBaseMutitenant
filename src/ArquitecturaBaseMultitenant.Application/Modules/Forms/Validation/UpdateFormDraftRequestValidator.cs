using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class UpdateFormDraftRequestValidator : AbstractValidator<UpdateFormDraftRequest>
{
    public UpdateFormDraftRequestValidator()
    {
        this.FormHeader(request => request.Name, request => request.Audience, request => request.SubmitLabel);
        RuleFor(request => request.Prefix).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        this.QuestionsAndTitles(request => request.Questions, request => request.Titles, questionsRequired: true);
    }
}
