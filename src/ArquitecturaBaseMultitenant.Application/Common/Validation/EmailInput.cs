using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Common.Validation;

/// <summary>Construye un <see cref="Email"/> desde texto de entrada y ata el error al campo si falla.</summary>
internal static class EmailInput
{
    public static Result<Email> Parse(string? value, string field)
    {
        var email = Email.Create(value);
        return email.IsSuccess ? email.Value : FieldErrors.Validation(field, ValidationTexts.EmailInvalid);
    }

    public static Result<Email?> ParseOptional(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return Result.Success<Email?>(null);
        var email = Email.Create(value);
        return email.IsSuccess ? email.Value : FieldErrors.Validation(field, ValidationTexts.EmailInvalid);
    }
}
