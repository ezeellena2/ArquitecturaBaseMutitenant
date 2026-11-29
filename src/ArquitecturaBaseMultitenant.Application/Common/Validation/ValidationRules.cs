using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Common.Validation;

/// <summary>Reglas reutilizables con mensajes traducidos y catálogos inyectados en cada validador.</summary>
public static class ValidationRules
{
    public static IRuleBuilderOptions<T, TProperty> Required<T, TProperty>(this IRuleBuilder<T, TProperty> ruleBuilder) =>
        ruleBuilder.NotEmpty().WithMessage(_ => ValidationTexts.Required);

    public static IRuleBuilderOptions<T, string?> MaxLength<T>(this IRuleBuilder<T, string?> ruleBuilder, int maxLength) =>
        ruleBuilder.MaximumLength(maxLength).WithMessage(_ => ValidationTexts.MaxLength);

    public static IRuleBuilderOptions<T, string?> PersonName<T>(this IRuleBuilderInitial<T, string?> ruleBuilder) =>
        ruleBuilder.Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .MaximumLength(TextLimits.PersonName).WithMessage(_ => ValidationTexts.MaxLength);

    public static IRuleBuilderOptions<T, string?> OrganizationName<T>(this IRuleBuilderInitial<T, string?> ruleBuilder) =>
        ruleBuilder.Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .MaximumLength(TextLimits.OrganizationName).WithMessage(_ => ValidationTexts.MaxLength);

    public static IRuleBuilderOptions<T, string?> ShortName<T>(this IRuleBuilderInitial<T, string?> ruleBuilder) =>
        ruleBuilder.Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .MaximumLength(TextLimits.ShortName).WithMessage(_ => ValidationTexts.MaxLength);

    public static IRuleBuilderOptions<T, string?> Description<T>(this IRuleBuilder<T, string?> ruleBuilder) =>
        ruleBuilder.MaximumLength(TextLimits.Description).WithMessage(_ => ValidationTexts.MaxLength);

    public static IRuleBuilderOptions<T, string?> LongText<T>(this IRuleBuilder<T, string?> ruleBuilder) =>
        ruleBuilder.MaximumLength(TextLimits.LongText).WithMessage(_ => ValidationTexts.MaxLength);

    /// <summary>El código que llega por correo o por SMS: presente, con el largo configurado y solo dígitos.</summary>
    public static IRuleBuilderOptions<T, string?> LoginCode<T>(this IRuleBuilderInitial<T, string?> ruleBuilder, int length) =>
        ruleBuilder.Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .Must(code => code!.Length == length && code.All(char.IsAsciiDigit))
            .WithMessage(_ => ValidationTexts.LoginCodeFormat);

    public static IRuleBuilderOptions<T, IReadOnlyCollection<string>?> ValidPermissions<T>(
        this IRuleBuilder<T, IReadOnlyCollection<string>?> ruleBuilder) =>
        ruleBuilder
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .Must(permissions => permissions is not null
                && permissions.All(permission => Permissions.All.Contains(permission, StringComparer.Ordinal)))
            .WithMessage(_ => ValidationTexts.PermissionUnknown);

    public static IRuleBuilderOptions<T, string?> ValidEmail<T>(
        this IRuleBuilderInitial<T, string?> ruleBuilder,
        Func<string>? requiredMessage = null) =>
        ruleBuilder.Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => requiredMessage is null ? ValidationTexts.Required : requiredMessage())
            .Must(email => Email.Create(email).IsSuccess).WithMessage(_ => ValidationTexts.EmailInvalid);

    public static IRuleBuilderOptions<T, string?> OptionalValidEmail<T>(this IRuleBuilderInitial<T, string?> ruleBuilder) =>
        ruleBuilder.Must(email => string.IsNullOrWhiteSpace(email) || Email.Create(email).IsSuccess)
            .WithMessage(_ => ValidationTexts.EmailInvalid);

    /// <summary>
    /// Exige exactamente un medio de contacto: correo válido o teléfono, nunca ambos. Es <c>internal</c> porque recibe
    /// <c>Expression</c>, que ninguna firma pública de Application expone (<c>ApplicationPublicApiTests</c>); la usan los
    /// validadores de Application.
    /// </summary>
    internal static void ContactEmailOrPhone<T, TPhone>(
        this AbstractValidator<T> validator,
        Expression<Func<T, string?>> email,
        Expression<Func<T, TPhone>> phone,
        Func<T, bool> hasPhone)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(phone);
        ArgumentNullException.ThrowIfNull(hasPhone);

        var readEmail = email.Compile();
        validator.RuleFor(email).ValidEmail().When(request => !hasPhone(request));
        validator.RuleFor(email)
            .Must(value => string.IsNullOrWhiteSpace(value))
            .When(hasPhone)
            .WithMessage(_ => ValidationTexts.EmailOrPhone);
        validator.RuleFor(phone)
            .Must((request, _) => string.IsNullOrWhiteSpace(readEmail(request)))
            .When(hasPhone)
            .WithMessage(_ => ValidationTexts.EmailOrPhone);
    }

    public static IRuleBuilderOptions<T, string?> ValidCurrency<T>(
        this IRuleBuilder<T, string?> ruleBuilder, ICurrencyCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return ruleBuilder.MustAsync(async (code, ct) =>
            code is null || (await catalog.FindAsync(code, ct))?.IsEnabled == true)
            .WithMessage(_ => ValidationTexts.CurrencyInvalid);
    }

    public static IRuleBuilderOptions<T, string?> ValidCountry<T>(
        this IRuleBuilder<T, string?> ruleBuilder, ICountryCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return ruleBuilder.MustAsync(async (code, ct) =>
            code is null || (await catalog.FindAsync(code, ct))?.IsEnabled == true)
            .WithMessage(_ => ValidationTexts.CountryInvalid);
    }

    public static IRuleBuilderOptions<T, string?> ValidTimeZone<T>(
        this IRuleBuilder<T, string?> ruleBuilder, ITimeZoneCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return ruleBuilder.MustAsync(async (id, ct) =>
            id is null || (await catalog.FindAsync(id, ct))?.IsEnabled == true)
            .WithMessage(_ => ValidationTexts.TimeZoneInvalid);
    }

    public static IRuleBuilderOptions<T, string?> ValidCulture<T>(
        this IRuleBuilder<T, string?> ruleBuilder, ICultureCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return ruleBuilder.MustAsync(async (code, ct) =>
            code is null || (await catalog.FindAsync(code, ct))?.IsEnabled == true)
            .WithMessage(_ => ValidationTexts.CultureInvalid);
    }

    public static IRuleBuilderOptions<T, string?> ValidTaxIdType<T>(
        this IRuleBuilder<T, string?> ruleBuilder, ITaxIdTypeCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return ruleBuilder.MustAsync(async (code, ct) =>
            code is null || (await catalog.FindAsync(code, ct))?.IsEnabled == true)
            .WithMessage(_ => ValidationTexts.TaxIdTypeInvalid);
    }
}
