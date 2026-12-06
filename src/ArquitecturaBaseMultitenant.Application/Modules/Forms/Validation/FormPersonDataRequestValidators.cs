using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

/// <summary>
/// El alta de un dato de las personas (E16): el nombre y el tipo. La clave (<c>KeyInvalid</c>), que el catálogo corresponda al tipo
/// (<c>SourceInvalid</c>) y lo repetido los decide el dominio bajo el bloqueo de las definiciones.
/// </summary>
internal sealed class CreateFormPersonDataRequestValidator : AbstractValidator<CreateFormPersonDataRequest>
{
    public CreateFormPersonDataRequestValidator()
    {
        RuleFor(request => request.Name).PersonDataName();
        RuleFor(request => request.Type).PersonDataType();
    }
}

/// <summary>Guardar un dato con la versión leída (E16): el nombre, el tipo, el estado y la versión; la clave no viaja.</summary>
internal sealed class UpdateFormPersonDataRequestValidator : AbstractValidator<UpdateFormPersonDataRequest>
{
    public UpdateFormPersonDataRequestValidator()
    {
        RuleFor(request => request.Name).PersonDataName();
        RuleFor(request => request.Type).PersonDataType();
        RuleFor(request => request.IsActive).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}

/// <summary>El listado de los datos: los órdenes de su lista y el estado.</summary>
internal sealed class ListFormPersonDataRequestValidator : PagedRequestValidator<ListFormPersonDataRequest>
{
    public ListFormPersonDataRequestValidator() : base(ListFormPersonDataRequest.SortableFields)
    {
        RuleFor(request => request.Status).IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}

/// <summary>Las listas para elegir de los datos van en su orden: no aceptan otro.</summary>
internal sealed class ListFormPersonDataLookupsRequestValidator : PagedRequestValidator<ListFormPersonDataLookupsRequest>
{
    public ListFormPersonDataLookupsRequestValidator() : base([])
    {
    }
}

/// <summary>
/// La tabla de valores (B4): los órdenes de su lista, el estado de la persona y, con <c>attribute</c>, el dato que ordena. Que sea
/// un dato activo de la organización lo decide el servicio, que lee los datos.
/// </summary>
internal sealed class ListFormPersonDataValuesRequestValidator : PagedRequestValidator<ListFormPersonDataValuesRequest>
{
    public ListFormPersonDataValuesRequestValidator() : base(ListFormPersonDataValuesRequest.SortableFields)
    {
        RuleFor(request => request.Status).IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.SortAttributeId).NotNull().WithMessage(_ => ValidationTexts.SortNotAllowed)
            .When(request => string.Equals(SortDescriptor.Parse(request.Sort)?.Field, "attribute", StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// Guardar los valores de una persona (B4): el cambio viene, con hasta un valor por dato activo. Cada valor (el dato, su largo y su
/// opción) lo decide <c>FormPersonDataValueEditor</c> bajo los bloqueos, con <c>ValueInvalid</c> en su campo.
/// </summary>
internal sealed class UpdateMemberPersonDataRequestValidator : AbstractValidator<UpdateMemberPersonDataRequest>
{
    public UpdateMemberPersonDataRequestValidator()
    {
        RuleFor(request => request.Values).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .Must(values => values!.Count <= FormPersonDataDefinition.MaxActive).WithMessage(_ => FormCatalogInputRules.TooMany);
    }
}

internal static class FormPersonDataInputRules
{
    public static IRuleBuilderOptions<T, string?> PersonDataName<T>(this IRuleBuilderInitial<T, string?> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .MaximumLength(FormsTextLimits.PersonDataName).WithMessage(_ => ValidationTexts.MaxLength);

    public static IRuleBuilderOptions<T, FormPersonDataType?> PersonDataType<T>(this IRuleBuilderInitial<T, FormPersonDataType?> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .IsInEnum().WithMessage(_ => ValidationTexts.Required);
}
