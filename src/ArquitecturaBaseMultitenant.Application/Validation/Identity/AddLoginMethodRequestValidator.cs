using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using FluentValidation;
namespace ArquitecturaBaseMultitenant.Application.Validation.Identity;

internal sealed class AddLoginMethodRequestValidator : AbstractValidator<AddLoginMethodRequest>
{
    public AddLoginMethodRequestValidator() =>
        this.ContactEmailOrPhone(request => request.Email, request => request.Phone, request => request.Phone is not null);
}
