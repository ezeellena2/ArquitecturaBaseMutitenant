using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class CreateFormRequestValidator : AbstractValidator<CreateFormRequest>
{
    public CreateFormRequestValidator()
    {
        this.FormHeader(request => request.Name, request => request.Audience, request => request.SubmitLabel);
        this.QuestionsAndTitles(request => request.Questions, request => request.Titles, questionsRequired: false);
    }
}
