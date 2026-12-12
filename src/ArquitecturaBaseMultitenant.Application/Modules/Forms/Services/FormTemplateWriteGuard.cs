using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormTemplateWriteGuard
{
    public static Result<string> CheckReason(string? value)
    {
        var reason = TextNormalizer.Clean(value);
        if (reason is null) return FieldErrors.On(FormTemplateErrors.ReasonRequired, "reason");
        return reason.Length <= TextLimits.Description ? reason : TooLong("reason", TextLimits.Description);
    }

    public static ValidationError BadName(string? name, int maxLength) => string.IsNullOrWhiteSpace(name)
        ? FieldErrors.Validation("name", ValidationTexts.Required)
        : TooLong("name", maxLength);

    public static ValidationError? CheckVersionInput(uint? version) =>
        version is > 0 ? null : FieldErrors.Validation("version", ValidationTexts.Required);

    public static void CheckVersion(IVersioned value, uint? expected)
    {
        if (value.Version != expected) throw new ConcurrencyConflictException("The library entry changed since it was read.");
    }

    private static ValidationError TooLong(string field, int maxLength) => FieldErrors.Validation(field,
        DisplayFormatter.FormatResource(ValidationTexts.MaxLength.Replace("{MaxLength}", "{0}", StringComparison.Ordinal),
            CultureInfo.CurrentCulture, maxLength));
}
