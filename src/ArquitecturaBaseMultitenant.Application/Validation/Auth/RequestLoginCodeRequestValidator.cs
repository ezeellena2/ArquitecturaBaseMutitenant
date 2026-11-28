using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Auth;

/// <summary>Exige un correo válido o un teléfono antes de pedir un código de ingreso.</summary>
internal sealed class RequestLoginCodeRequestValidator : AbstractValidator<RequestLoginCodeRequest>
{
    public RequestLoginCodeRequestValidator() =>
        this.ContactEmailOrPhone(request => request.Email, request => request.Phone, request => request.Phone is not null);
}
