using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

/// <summary>
/// Las reglas de forma que comparten el alta y el guardado de un catálogo. El largo del texto y del detalle, y el valor según el
/// tipo, los decide el dominio con su código (<c>Forms.Catalog.ItemTextTooLong</c>, <c>ValueInvalid</c>…); acá va lo que el
/// dominio da por cumplido: un código y un texto presentes, y el código dentro de su largo. Las que reciben <c>Expression</c> son
/// <c>internal</c> (<c>ApplicationPublicApiTests</c>), como <c>AssistantRequestRules</c>.
/// </summary>
internal static class FormCatalogInputRules
{
    public static string TooMany => FormsTexts.Get("Forms.Validation.TooMany");
    public static string TooManyFields => FormsTexts.Get(FormCatalogErrors.TooManyFieldsCode);
    public static string Repeated => FormsTexts.Get("Forms.Validation.Repeated");

    /// <summary>
    /// Las opciones del pedido, igual en el alta y en el guardado: hasta 10.000 de una vez (KAN-136), y con eso cada una presente y
    /// con lo suyo (<see cref="Item"/>; en el alta todas son nuevas) y ningún id ni id local repetido (<see cref="IsRepeated"/>).
    /// </summary>
    internal static void Items<T>(this AbstractValidator<T> validator, Expression<Func<T, IReadOnlyList<FormCatalogItemInput>?>> items,
        bool created)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(items);

        var each = Each(items);
        var itemsOf = items.Compile();
        validator.RuleFor(items).Must(FewEnoughItems).WithMessage(_ => TooMany);
        validator.RuleForEach(each).NotNull().WithMessage(_ => ValidationTexts.Required)
            .ChildRules(item => Item(item, created))
            .When(request => FewEnoughItems(itemsOf(request)));
        validator.RuleForEach(each).Must((request, item, context) => !IsRepeated(itemsOf(request), item, context))
            .WithMessage(_ => Repeated)
            .When(request => FewEnoughItems(itemsOf(request)));
    }

    private static bool FewEnoughItems(IReadOnlyList<FormCatalogItemInput>? items) => items is not { Count: > FormCatalogLimits.MaxItems };

    /// <summary>
    /// Los campos y la presentación (E13), igual en el alta y en el guardado: hasta 20 campos (<see cref="FewEnoughFields"/>), y
    /// con eso cada uno presente, con su forma (<see cref="Field"/>) y una sola vez (<see cref="IsOnceIn"/>); la presentación, si
    /// viene, con la suya (<see cref="Presentation"/>).
    /// </summary>
    internal static void FieldsAndPresentation<T>(this AbstractValidator<T> validator,
        Expression<Func<T, IReadOnlyList<FormCatalogFieldInput>?>> fields, Expression<Func<T, FormCatalogPresentationInput?>> presentation)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(presentation);

        var each = Each(fields);
        var fieldsOf = fields.Compile();
        var presentationOf = presentation.Compile();
        validator.RuleFor(fields).Must(FewEnoughFields).WithMessage(_ => TooManyFields);
        validator.RuleForEach(each).NotNull().WithMessage(_ => ValidationTexts.Required).ChildRules(Field)
            .When(request => FewEnoughFields(fieldsOf(request)));
        validator.RuleForEach(each).Must((request, field) => IsOnceIn(fieldsOf(request), field))
            .WithMessage(_ => Repeated).When(request => FewEnoughFields(fieldsOf(request)));
        validator.RuleFor(presentation).ChildRules(input => Presentation(input!))
            .When(request => presentationOf(request) is not null);
    }

    /// <summary>
    /// La misma lista vista como <c>IEnumerable</c>, que es lo que pide <c>RuleForEach</c>: el cuerpo es el mismo, así el campo del
    /// error (<c>items.{i}</c>, <c>fields.{i}</c>) no cambia.
    /// </summary>
    private static Expression<Func<T, IEnumerable<TItem>?>> Each<T, TItem>(Expression<Func<T, IReadOnlyList<TItem>?>> list) =>
        Expression.Lambda<Func<T, IEnumerable<TItem>?>>(list.Body, list.Parameters);

    /// <summary>Una opción del pedido; en el alta todas son nuevas, con su id local y sin id del servidor.</summary>
    public static void Item(InlineValidator<FormCatalogItemInput> item, bool created)
    {
        ArgumentNullException.ThrowIfNull(item);
        item.RuleFor(input => input.Code).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .MaximumLength(FormsTextLimits.OptionCode).WithMessage(_ => ValidationTexts.MaxLength);
        item.RuleFor(input => input.Text).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        item.RuleFor(input => input.IsActive).NotNull().WithMessage(_ => ValidationTexts.Required);
        item.RuleFor(input => input.LocalId).NotEmpty().When(input => created || input.ItemId is null)
            .WithMessage(_ => ValidationTexts.Required);
        item.RuleFor(input => input.ItemId).Null().When(_ => created)
            .WithMessage(_ => FormsTexts.Get(FormCatalogErrors.ItemNotFoundCode));
        item.RuleFor(input => input.ItemId).NotEqual(Guid.Empty).WithMessage(_ => FormsTexts.Get(FormCatalogErrors.ItemNotFoundCode));
    }

    /// <summary>
    /// Un campo de las opciones (E13): uno guardado con su id o uno nuevo con su id local, con nombre, tipo y sus dos reglas; la clave,
    /// si viene, con su forma, y el largo de un texto de 1 a 300. Que el tipo admita las reglas, la fuente y la clave repetida los
    /// decide el dominio (<c>Forms.Catalog.FieldInvalid</c> y <c>FieldKeyDuplicate</c>). Más de 20 en el pedido se corta antes, en
    /// <see cref="FewEnoughFields"/>: el servicio bloquea la fuente de cada campo, y un pedido así no llega a bloquear ninguna.
    /// </summary>
    public static void Field(InlineValidator<FormCatalogFieldInput> field)
    {
        ArgumentNullException.ThrowIfNull(field);
        field.RuleFor(input => input.Name).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .MaximumLength(FormsTextLimits.FieldName).WithMessage(_ => ValidationTexts.MaxLength);
        field.RuleFor(input => input.Type).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .IsInEnum().WithMessage(_ => ValidationTexts.Required);
        field.RuleFor(input => input.Required).NotNull().WithMessage(_ => ValidationTexts.Required);
        field.RuleFor(input => input.Unique).NotNull().WithMessage(_ => ValidationTexts.Required);
        field.RuleFor(input => input.LocalId).NotEmpty().When(input => input.Id is null).WithMessage(_ => ValidationTexts.Required);
        field.RuleFor(input => input.Id).NotEqual(Guid.Empty).WithMessage(_ => FieldInvalid);
        field.RuleFor(input => input.Key).Must(FormCatalogField.IsValidKey).When(input => input.Key is not null).WithMessage(_ => FieldInvalid);
        field.RuleFor(input => input.MaxLength).InclusiveBetween(1, FormsTextLimits.FieldTextLength).WithMessage(_ => FieldInvalid);
        field.RuleFor(input => input.SourceCatalogId).NotEqual(Guid.Empty).WithMessage(_ => FieldInvalid);
        field.RuleFor(input => input.Role).IsInEnum().WithMessage(_ => FieldInvalid);
    }

    /// <summary>
    /// Hasta 20 campos activos en el pedido (<c>fields</c>, con el texto de <c>Forms.Catalog.TooManyFields</c>): con más, el pedido
    /// no se revisa campo por campo ni llega al servicio, que bloquea la fuente de cada uno antes de leer el catálogo.
    /// </summary>
    public static bool FewEnoughFields(IReadOnlyList<FormCatalogFieldInput?>? fields) => fields is not { Count: > FormCatalogLimits.MaxFields };

    /// <summary>Qué va en WhatsApp (E13): el título y la descripción, cada uno con hasta 24 lugares; que existan lo decide el dominio.</summary>
    public static void Presentation(InlineValidator<FormCatalogPresentationInput> presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        presentation.RuleFor(input => input.Title).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .Must(places => places!.Count <= FormCatalogLimits.MaxPresentationPlaces).WithMessage(_ => TooMany);
        presentation.RuleFor(input => input.Description).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .Must(places => places!.Count <= FormCatalogLimits.MaxPresentationPlaces).WithMessage(_ => TooMany);
        presentation.RuleForEach(input => input.Title).NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .When(input => input.Title is not { Count: > FormCatalogLimits.MaxPresentationPlaces });
        presentation.RuleForEach(input => input.Description).NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .When(input => input.Description is not { Count: > FormCatalogLimits.MaxPresentationPlaces });
    }

    /// <summary>
    /// Si el id o el id local de <paramref name="field"/> va una sola vez entre los campos del pedido; si se repite, se marcan todos,
    /// en <c>fields.{i}</c>. Son hasta 20, así compararlos de a pares no pesa.
    /// </summary>
    public static bool IsOnceIn(IReadOnlyList<FormCatalogFieldInput?>? fields, FormCatalogFieldInput? field)
    {
        if (fields is null || field is null) return true;
        return field switch
        {
            { Id: { } id } => fields.Count(other => other?.Id == id) == 1,
            { LocalId: { Length: > 0 } localId } => fields.Count(other => other is { Id: null }
                && string.Equals(other.LocalId, localId, StringComparison.Ordinal)) == 1,
            _ => true,
        };
    }

    private static string FieldInvalid => FormsTexts.Get(FormCatalogErrors.FieldInvalidCode);

    /// <summary>Los filtros de miembros o de contactos: su forma y sus topes; las columnas y los operadores los valida la fuente.</summary>
    public static void Filters(InlineValidator<FormCatalogFiltersInput> filters)
    {
        ArgumentNullException.ThrowIfNull(filters);
        filters.RuleFor(input => input.SourceVersion).NotNull().WithMessage(_ => ValidationTexts.Required);
        filters.RuleFor(input => input.ExcludeRecipient).NotNull().WithMessage(_ => ValidationTexts.Required);
        filters.RuleFor(input => input.Conditions).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .Must(conditions => conditions!.Count <= FormCatalogLimits.MaxConditions).WithMessage(_ => TooMany);
        filters.RuleForEach(input => input.Conditions).ChildRules(condition =>
        {
            condition.RuleFor(input => input.Column).NotEmpty().WithMessage(_ => ValidationTexts.Required);
            condition.RuleFor(input => input.Operator).NotEmpty().WithMessage(_ => ValidationTexts.Required);
            condition.RuleFor(input => input.Values).Cascade(CascadeMode.Stop)
                .NotNull().WithMessage(_ => ValidationTexts.Required)
                .Must(values => values!.Count <= FormCatalogLimits.MaxConditionValues).WithMessage(_ => TooMany);
            condition.RuleForEach(input => input.Values).Cascade(CascadeMode.Stop)
                .NotEmpty().WithMessage(_ => ValidationTexts.Required)
                .MaximumLength(FormCatalogLimits.MaxConditionValueLength).WithMessage(_ => ValidationTexts.MaxLength);
        });
        filters.RuleFor(input => input.Sort).ChildRules(sort =>
        {
            sort.RuleFor(input => input!.Column).NotEmpty().WithMessage(_ => ValidationTexts.Required);
            sort.RuleFor(input => input!.Descending).NotNull().WithMessage(_ => ValidationTexts.Required);
        }).When(input => input.Sort is not null);
    }

    private const string ItemCountsKey = "Forms.Catalog.ItemCounts";

    /// <summary>
    /// Si el id local o el id de opción de <paramref name="item"/> se repite entre las opciones del pedido; la regla marca cada
    /// opción que lo lleva, en <c>items.{i}</c>. Las cuentas se arman de una pasada, una vez por validación, y quedan en el
    /// contexto: ninguna opción se compara contra todas las demás, así un pedido con muchas opciones llega rápido al tope del
    /// servicio (<c>TooManyItems</c>, 409). Va en un <c>Must</c> con su mensaje, no en un <c>Custom</c>, que no lo lleva.
    /// </summary>
    public static bool IsRepeated<T>(IReadOnlyList<FormCatalogItemInput?>? items, FormCatalogItemInput? item, ValidationContext<T> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (items is null || item is null) return false;
        var counts = context.RootContextData.TryGetValue(ItemCountsKey, out var cached) && cached is ItemCounts known
            && ReferenceEquals(known.Items, items)
            ? known
            : ItemCounts.Of(items);
        context.RootContextData[ItemCountsKey] = counts;
        return item switch
        {
            { ItemId: { } itemId } => counts.Ids[itemId] > 1,
            { LocalId: { Length: > 0 } localId } => counts.Locals[localId] > 1,
            _ => false,
        };
    }

    /// <summary>Cuántas veces va cada id de opción y cada id local (de las opciones nuevas) entre las opciones de un pedido.</summary>
    private sealed record ItemCounts(IReadOnlyList<FormCatalogItemInput?> Items, Dictionary<Guid, int> Ids, Dictionary<string, int> Locals)
    {
        public static ItemCounts Of(IReadOnlyList<FormCatalogItemInput?> items)
        {
            var ids = new Dictionary<Guid, int>();
            var locals = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var item in items)
            {
                if (item?.ItemId is { } itemId) ids[itemId] = ids.GetValueOrDefault(itemId) + 1;
                else if (item is { LocalId.Length: > 0 }) locals[item.LocalId] = locals.GetValueOrDefault(item.LocalId) + 1;
            }
            return new ItemCounts(items, ids, locals);
        }
    }
}
