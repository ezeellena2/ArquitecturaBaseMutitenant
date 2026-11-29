using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Validation;

/// <summary>
/// Reglas de forma compartidas por los pedidos del asistente; las de negocio viven en los servicios. Reciben <c>Expression</c>,
/// por eso son <c>internal</c> (<c>ApplicationPublicApiTests</c>), como <c>WhatsAppRequestRules</c>.
/// </summary>
internal static class AssistantRequestRules
{
    /// <summary>
    /// Un modelo, igual en el alta y en la edición: el nombre, el proveedor y su modelo, las dos tarifas, los datos técnicos y si
    /// está activo. La edición suma la versión después.
    /// </summary>
    internal static void ModelFields<T>(this AbstractValidator<T> validator, Expression<Func<T, string?>> name,
        Expression<Func<T, AssistantProvider?>> provider, Expression<Func<T, string?>> providerModelId,
        Expression<Func<T, Money?>> inputPrice, Expression<Func<T, Money?>> outputPrice,
        Expression<Func<T, AssistantModelTechnicalRequest?>> technical, Expression<Func<T, bool?>> isActive)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(providerModelId);
        ArgumentNullException.ThrowIfNull(inputPrice);
        ArgumentNullException.ThrowIfNull(outputPrice);
        ArgumentNullException.ThrowIfNull(technical);
        ArgumentNullException.ThrowIfNull(isActive);

        validator.RuleFor(name).NotEmpty().WithMessage(_ => AssistantTexts.Get("Assistant.Validation.Required"));
        validator.RuleFor(name).MaximumLength(TextLimits.Description).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        validator.RuleFor(provider).Must(value => value is not null && Enum.IsDefined(value.Value)).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.SelectionInvalid"));
        validator.RuleFor(providerModelId).NotEmpty().WithMessage(_ => AssistantTexts.Get("Assistant.Validation.Required"));
        validator.RuleFor(providerModelId).MaximumLength(TextLimits.Description).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        validator.RuleFor(inputPrice).Must(AssistantContractPolicy.IsValidTariff).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.PriceInvalid"));
        validator.RuleFor(outputPrice).Must(AssistantContractPolicy.IsValidTariff).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.PriceInvalid"));
        validator.RuleFor(technical).NotNull().WithMessage(_ => AssistantTexts.Get("Assistant.Validation.Required"));
        validator.RuleFor(technical).SetValidator(new AssistantModelTechnicalRequestValidator()!);
        validator.RuleFor(isActive).NotNull().WithMessage(_ => AssistantTexts.Get("Assistant.Validation.Required"));
    }

    /// <summary>El mes del uso, <c>aaaa-mm</c>, igual en la organización y en Plataforma.</summary>
    internal static void UsageMonth<T>(this AbstractValidator<T> validator, Expression<Func<T, string?>> month)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(month);

        validator.RuleFor(month).Must(IsValidMonth).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.MonthInvalid"));
    }

    /// <summary>La página del uso, igual en la organización y en Plataforma: sin dato vale la de siempre.</summary>
    internal static void UsagePage<T>(this AbstractValidator<T> validator, Expression<Func<T, int?>> page, Expression<Func<T, int?>> pageSize)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(pageSize);

        validator.RuleFor(page).Must(value => value is null || value is >= 1 and <= PagedRequest.MaxPage).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.PageInvalid"));
        validator.RuleFor(pageSize).Must(value => value is null || PagedRequest.AllowedPageSizes.Contains(value.Value)).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.PageInvalid"));
    }

    /// <summary>
    /// El final de las dos configuraciones, la de la organización y la de Plataforma: qué hacer con la clave del proveedor, su
    /// largo, la versión y, al final, que la clave llegue solo para reemplazarla.
    /// </summary>
    internal static void KeyAndVersion<T>(this AbstractValidator<T> validator, Expression<Func<T, AssistantKeyAction?>> keyAction,
        Expression<Func<T, string?>> apiKey, Expression<Func<T, uint?>> version)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(keyAction);
        ArgumentNullException.ThrowIfNull(apiKey);
        ArgumentNullException.ThrowIfNull(version);

        var actionOf = keyAction.Compile();
        validator.RuleFor(keyAction).Must(value => value is not null && Enum.IsDefined(value.Value)).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.SelectionInvalid"));
        validator.RuleFor(apiKey).MaximumLength(TextLimits.LongText).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.KeyTooLong"));
        validator.RuleFor(version).NotNull().WithMessage(_ => AssistantTexts.Get("Assistant.Validation.VersionRequired"));
        validator.RuleFor(apiKey).Must((request, key) => actionOf(request) == AssistantKeyAction.Replace ? !string.IsNullOrWhiteSpace(key) : key is null).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.KeyUnexpected"));
    }

    private static bool IsValidMonth(string? value) =>
        value is { Length: 7 } && value[4] == '-' && value.AsSpan(0, 4).ContainsAnyExceptInRange('0', '9') == false
        && value.AsSpan(5, 2).ContainsAnyExceptInRange('0', '9') == false && int.TryParse(value.AsSpan(0, 4), out var year)
        && year is >= 1 and <= 9999 && int.TryParse(value.AsSpan(5, 2), out var month) && month is >= 1 and <= 12;
}
