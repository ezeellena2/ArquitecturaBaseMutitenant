using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Legal;

/// <summary>Exige la confirmación de un correo válido antes de consultar la cuenta.</summary>
internal sealed class RequestDataExportRequestValidator : AbstractValidator<RequestDataExportRequest>
{
    public RequestDataExportRequestValidator() =>
        RuleFor(request => request.ConfirmedEmail).ValidEmail();
}
