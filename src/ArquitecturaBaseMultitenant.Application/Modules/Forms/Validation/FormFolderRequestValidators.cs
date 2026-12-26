using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

/// <summary>El emoji no se mira acá: tiene su propio código de error, que devuelve el servicio.</summary>
internal sealed class CreateFormFolderRequestValidator : AbstractValidator<CreateFormFolderRequest>
{
    public CreateFormFolderRequestValidator()
    {
        RuleFor(request => request.Name).FolderName();
        RuleFor(request => request.ParentFolderId)
            .Must(id => id is null || id.Value != Guid.Empty)
            .WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.FormIds)
            .Must(ids => ids is null || ids.Count <= FormFolderLimits.MaxBatchFormIds)
            .WithMessage(_ => FormCatalogInputRules.TooMany);
    }
}

/// <summary>Sin versión no se edita: no se sabría si otra persona la cambió.</summary>
internal sealed class UpdateFormFolderRequestValidator : AbstractValidator<UpdateFormFolderRequest>
{
    public UpdateFormFolderRequestValidator()
    {
        RuleFor(request => request.Name).FolderName();
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}

/// <summary>Un destino ausente es el primer nivel; uno en ceros es un error de quien llama.</summary>
internal sealed class MoveFormFolderRequestValidator : AbstractValidator<MoveFormFolderRequest>
{
    public MoveFormFolderRequestValidator()
    {
        RuleFor(request => request.ParentFolderId)
            .Must(id => id is null || id.Value != Guid.Empty)
            .WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}

/// <summary>Exige la versión, que ata el borrado a los recuentos que la persona leyó.</summary>
internal sealed class DeleteFormFolderRequestValidator : AbstractValidator<DeleteFormFolderRequest>
{
    public DeleteFormFolderRequestValidator()
    {
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}

/// <summary>Limita cuántas carpetas se piden por identificador, para que la consulta no crezca con lo que mande quien llama.</summary>
internal sealed class ListFormFolderOptionsRequestValidator : PagedRequestValidator<ListFormFolderOptionsRequest>
{
    public ListFormFolderOptionsRequestValidator() : base([])
    {
        RuleFor(request => request.Scope)
            .Must(scope => scope is null
                || string.Equals(scope, "forms", StringComparison.OrdinalIgnoreCase)
                || string.Equals(scope, "catalogs", StringComparison.OrdinalIgnoreCase))
            .WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.Ids).Must(ids => ids is null || ids.Count <= FormFolderLimits.MaxOptionIds)
            .WithMessage(_ => FormCatalogInputRules.TooMany);
        RuleForEach(request => request.Ids).NotEqual(Guid.Empty).WithMessage(_ => ValidationTexts.FilterInvalid)
            .When(request => request.Ids is not { Count: > FormFolderLimits.MaxOptionIds });
    }
}

/// <summary>Una carpeta en ceros daría una lista vacía sin decir por qué.</summary>
internal sealed class SearchFormFolderMenuFormsRequestValidator : PagedRequestValidator<SearchFormFolderMenuFormsRequest>
{
    public SearchFormFolderMenuFormsRequestValidator() : base([])
    {
        RuleFor(request => request.FolderId).NotEqual(Guid.Empty).WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}

/// <summary>Solo página y búsqueda: la carpeta viene en la ruta y la comprueba el servicio.</summary>
internal sealed class ListFormFolderFormsRequestValidator : PagedRequestValidator<ListFormFolderFormsRequest>
{
    public ListFormFolderFormsRequestValidator() : base([])
    {
    }
}

/// <summary>Hasta 200 en cada lista, para que un guardado enorme no frene las carpetas de toda la organización.</summary>
internal sealed class UpdateFormFolderFormsRequestValidator : AbstractValidator<UpdateFormFolderFormsRequest>
{
    public UpdateFormFolderFormsRequestValidator()
    {
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.AddFormIds)
            .Must(ids => ids is null || ids.Count <= FormFolderLimits.MaxBatchFormIds)
            .WithMessage(_ => FormCatalogInputRules.TooMany);
        RuleFor(request => request.RemoveFormIds)
            .Must(ids => ids is null || ids.Count <= FormFolderLimits.MaxBatchFormIds)
            .WithMessage(_ => FormCatalogInputRules.TooMany);
    }
}

/// <summary>Una lista ausente no es lo mismo que sacar todas: hay que mandarla, aunque sea vacía.</summary>
internal sealed class UpdateAssignedFoldersRequestValidator : AbstractValidator<UpdateAssignedFoldersRequest>
{
    public UpdateAssignedFoldersRequestValidator()
    {
        RuleFor(request => request.Revision).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.FolderIds).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .Must(ids => ids!.Count <= FormFolderLimits.MaxFoldersPerOrganization)
            .WithMessage(_ => FormCatalogInputRules.TooMany);
    }
}

/// <summary>El nombre se valida igual al crear y al editar.</summary>
internal static class FormFolderInputRules
{
    public static IRuleBuilderOptions<T, string?> FolderName<T>(this IRuleBuilderInitial<T, string?> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage(_ => ValidationTexts.Required)
            .Must(name => name!.Trim().Length <= FormsTextLimits.FolderName).WithMessage(_ => ValidationTexts.MaxLength)
            .Must(name => FormIcon.IsStorable(name!.Trim())).WithMessage(_ => ValidationTexts.FilterInvalid);
}
