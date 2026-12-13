using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

/// <summary>La revisión: el archivo o lo pegado, el modo y la versión de la pantalla; las cuatro listas van sin orden elegido.</summary>
internal sealed class FormCatalogImportPreviewRequestValidator : PagedRequestValidator<FormCatalogImportPreviewRequest>
{
    public FormCatalogImportPreviewRequestValidator() : base([])
    {
        this.ImportInput(request => request.Content, request => request.Source!, request => request.Source is not null,
            request => request.Mode, request => request.Version);
    }
}

/// <summary>Aplicar: lo mismo que la revisión, con el SHA-256 de lo revisado y las confirmaciones (C7).</summary>
internal sealed class ApplyFormCatalogImportRequestValidator : AbstractValidator<ApplyFormCatalogImportRequest>
{
    public ApplyFormCatalogImportRequestValidator()
    {
        this.ImportInput(request => request.Content, request => request.Source!, request => request.Source is not null,
            request => request.Mode, request => request.Version);
        // Un SHA-256 que no es el de estos bytes da FileChanged al aplicar, con el formato que tenga.
        RuleFor(request => request.Sha256).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.ConfirmedDeactivations).GreaterThanOrEqualTo(0).When(request => request.ConfirmedDeactivations is not null)
            .WithMessage(_ => ValidationTexts.NumberRange);
    }
}

internal static class FormCatalogImportValidationRules
{
    internal static void ImportInput<T>(this AbstractValidator<T> validator, Expression<Func<T, Stream?>> content,
        Expression<Func<T, FormCatalogImportSource>> source, Func<T, bool> usesSource,
        Expression<Func<T, FormCatalogImportMode?>> mode, Expression<Func<T, uint?>> version)
    {
        validator.RuleFor(content).Must((request, stream) => usesSource(request) == (stream is null))
            .WithMessage((request, _) => request is not null && usesSource(request) ? ValidationTexts.FilterInvalid : ValidationTexts.Required)
            .OverridePropertyName("file");
        validator.RuleFor(source).SetValidator(new FormCatalogImportSourceValidator());
        validator.RuleFor(mode).NotNull().WithMessage(_ => ValidationTexts.Required)
            .IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        validator.RuleFor(version).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}

internal sealed class FormCatalogImportSourceValidator : AbstractValidator<FormCatalogImportSource>
{
    public FormCatalogImportSourceValidator()
    {
        RuleFor(source => source.TurnId).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        RuleFor(source => source.ProposalId).NotEmpty().WithMessage(_ => ValidationTexts.Required);
    }
}

/// <summary>La plantilla: un tipo de valor conocido, o ninguno.</summary>
internal sealed class FormCatalogTemplateRequestValidator : AbstractValidator<FormCatalogTemplateRequest>
{
    public FormCatalogTemplateRequestValidator()
    {
        RuleFor(request => request.ValueType).IsInEnum().When(request => request.ValueType is not null)
            .WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}
