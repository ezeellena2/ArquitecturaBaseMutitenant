using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using CatalogCondition = ArquitecturaBaseMultitenant.Domain.Forms.FormCatalogCondition;
using CatalogFilters = ArquitecturaBaseMultitenant.Domain.Forms.FormCatalogFilters;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma la vista previa de unos filtros ya validados (§4, §4b y flujo 6 de la E12), con la persona o el cliente de ejemplo como
/// destinatario, sin tomar su identidad ni escribir nada. Trae hasta 200 opciones: la fuente lee una fila más para avisar
/// <c>exceedsLimit</c>, y solo entonces cuenta el total exacto. Un nombre de más de 30 caracteres se corta con la regla de la 36
/// y va entero en el detalle; el detalle pedido (roles, empresas o etiquetas) va separado por comas.
/// </summary>
internal sealed class FormCatalogPreviewBuilder(IMemberDirectoryReader members, IStructuredContactSource contacts,
    IFormCatalogReader catalogs, IFormPersonDataReader personData, FormRecipientFilterPolicy recipientFilters, FormOfferBuilder offers)
{
    private const string Separator = " · ";

    private static readonly FormCatalogOfferPreviewResponse Unavailable = new(FormCatalogOfferPreviewStatus.FilterUnavailable, 0, [], null);

    /// <summary>
    /// «Como si lo recibiera» (E16, B9): la pregunta con sus filtros sin guardar, para la persona de ejemplo de la organización (o,
    /// sin ella, la vista oficial, solo con los fijos), sin escribir ni tomar bloqueos. «Lista» trae el total exacto y hasta 20
    /// opciones con la presentación de la pregunta; «Le falta el dato», cuál, y sin opciones; «El filtro no funciona», ninguna: un
    /// campo que ya no es «Filtro», un dato dado de baja o de otra fuente, un valor que no es de su tipo o un catálogo que no es a mano.
    /// La forma de los filtros y la persona de otra organización son errores del pedido. Sin <paramref name="withSampleData"/>
    /// (quien pide no puede ver los datos de las personas, decisión del 2026-12-06), la persona de ejemplo no cambia nada: llega
    /// la vista oficial, así sus opciones o «Le falta el dato» no dejan deducir su dato.
    /// </summary>
    public async Task<Result<FormCatalogOfferPreviewResponse>> BuildOfferAsync(FormCatalogOfferPreviewRequest request, bool withSampleData,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var filters = request.Filters ?? [];
        if (FormRecipientFilterPolicy.CheckUnsavedShape(filters) is { } misshapen) return misshapen;
        if (await catalogs.FindAsync(request.CatalogId, ct) is not { } catalog) return FormCatalogErrors.NotFound;
        IReadOnlyDictionary<Guid, string>? sampleValues = null;
        if (request.SampleMemberId is { } memberId)
        {
            if (await members.FindSampleAsync(memberId, ct) is null) return FormCatalogErrors.SampleMemberNotFound;
            if (withSampleData) sampleValues = await personData.ListMemberValuesAsync(memberId, ct);
        }

        if (catalog is not { Source: FormCatalogSource.Manual, IsActive: true }) return Unavailable;
        var decided = await recipientFilters.DecideUnsavedAsync(catalog.Id, filters, ct);
        if (decided.IsFailure) return Unavailable;
        var preview = await offers.PreviewForSampleAsync(Question(catalog.Id, request.Multiple, decided.Value, request.Presentation), catalog,
            sampleValues, ct);
        if (preview is null)
            return FieldErrors.Validation("presentation", FormsTexts.Get(FormCatalogErrors.PresentationInvalidCode));
        if (preview.Outcome.ProblemCode == FormOfferErrors.RecipientDataMissingCode)
            return new FormCatalogOfferPreviewResponse(FormCatalogOfferPreviewStatus.RecipientDataMissing, 0, [], preview.Outcome.DataName);
        if (preview.Outcome.ProblemCode is not null) return Unavailable;

        var total = await personData.CountOfferOptionsAsync(new FormOfferOptionCountQuery(catalog.Id, preview.Outcome.Match, []), ct);
        return new FormCatalogOfferPreviewResponse(FormCatalogOfferPreviewStatus.Ready, total.Max,
            [.. preview.Options.Select(option => new FormCatalogOfferPreviewOption(option.Text, option.Detail))], null);
    }

    /// <summary>
    /// El máximo por persona con los filtros sin guardar (E16, B9, precisión 7), con la misma cuenta que los avisos de publicar: las
    /// opciones que dejan los fijos, agrupadas por los campos según quien lo recibe entre las combinaciones de las personas activas
    /// con <c>formrecords.create</c>, el tope de WhatsApp de la pregunta y cuántas de esas personas no tienen cada dato. No escribe ni
    /// toma bloqueos. Un filtro que no sirve es un error en <c>filters.{j}</c>.
    /// </summary>
    public async Task<Result<FormCatalogOfferMaximumsResponse>> BuildMaximumsAsync(FormCatalogOfferMaximumsRequest request,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var filters = request.Filters ?? [];
        if (FormRecipientFilterPolicy.CheckUnsavedShape(filters) is { } misshapen) return misshapen;
        if (await catalogs.FindAsync(request.CatalogId, ct) is not { } catalog) return FormCatalogErrors.NotFound;
        var decided = await recipientFilters.DecideUnsavedAsync(catalog.Id, filters, ct);
        if (decided.IsFailure) return decided.Error;
        var official = await offers.ResolveOfficialFiltersAsync(Question(catalog.Id, request.Multiple, decided.Value, null), catalog, ct);
        if (official.ProblemCode is not null) return FormDraftErrors.RecipientFilterInvalid(0);

        FormOfferRecipientField[] recipientFields = [.. decided.Value.Where(item => item.Data is not null)
            .Select(item => new FormOfferRecipientField(item.Field.Key, item.Data!.Id, item.Data.CatalogId!.Value))];
        var count = await personData.CountOfferOptionsAsync(new FormOfferOptionCountQuery(catalog.Id, official.Match, recipientFields), ct);
        var limit = request.Multiple == true ? FormLimits.MaxMultiChoiceOptions : FormLimits.MaxCatalogChoiceOptions;
        return new FormCatalogOfferMaximumsResponse(count.Max, recipientFields.Length == 0 ? null : count.MaxLabel, limit,
            [.. decided.Value.Select(item => item.Data).OfType<FormPersonDataActiveRow>().DistinctBy(data => data.Id)
                .Select(data => new FormPersonDataMissingCount(data.Id, data.Name, count.PeopleWithoutData.GetValueOrDefault(data.Id)))]);
    }

    /// <summary>La pregunta sin guardar como la sella la versión: sus filtros con el valor canónico y su presentación propia.</summary>
    private static StructuredFormQuestion Question(Guid catalogId, bool? multiple, IReadOnlyList<FormUnsavedRecipientFilter> filters,
        FormCatalogPresentationDetail? presentation) =>
        new(Guid.Empty, multiple == true ? StructuredQuestionType.MultiChoice : StructuredQuestionType.Choice, string.Empty, null, false,
            null, null, null, null, catalogId,
            presentation is null ? null : new StructuredOptionPresentation(presentation.Title, presentation.Description), [],
            [.. filters.Select(item => new StructuredOptionFilter(item.Filter.FieldId, item.Filter.PersonDataId, item.Filter.Value))]);

    public async Task<FormCatalogPreviewResponse> BuildAsync(FormCatalogSource source, CatalogFilters filters, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filters);
        if (source == FormCatalogSource.Members)
        {
            var list = await members.ListAsync(MembersQuery(filters, FormCatalogLimits.PreviewOptions), ct);
            return new FormCatalogPreviewResponse([.. list.Rows.Select(row => Option(row.Name, row.Details))], list.Total, list.ExceedsLimit);
        }

        if (source != FormCatalogSource.Contacts) throw new ArgumentOutOfRangeException(nameof(source), source, "Only a filtered catalog has a preview.");
        var page = await contacts.ListAsync(ContactsQuery(filters, FormCatalogLimits.PreviewOptions), ct);
        var withTags = filters.Detail == ContactsCatalogSource.Tags;
        return new FormCatalogPreviewResponse([.. page.Contacts.Select(contact => Option(contact.Name, withTags ? contact.Tags : []))],
            page.Total, page.ExceedsLimit);
    }

    /// <summary>Las condiciones de «Miembros» en la consulta del directorio; las columnas y los valores ya los validó la fuente.</summary>
    public static MemberDirectoryQuery MembersQuery(CatalogFilters filters, int limit) =>
        MembersQuery(filters, limit, excludedMemberId: filters?.SampleId, excludedUserId: null);

    /// <summary>Igual que <see cref="MembersQuery(CatalogFilters, int)"/> pero excluyendo a la cuenta destinataria al armar la oferta.</summary>
    public static MemberDirectoryQuery MembersQueryForRecipient(CatalogFilters filters, int limit, Guid? recipientUserId) =>
        MembersQuery(filters, limit, excludedMemberId: null, excludedUserId: recipientUserId);

    private static MemberDirectoryQuery MembersQuery(CatalogFilters filters, int limit, Guid? excludedMemberId, Guid? excludedUserId)
    {
        ArgumentNullException.ThrowIfNull(filters);
        var conditions = filters.Conditions;
        return new MemberDirectoryQuery(limit)
        {
            Names = [.. conditions.Where(condition => condition.Column == MembersCatalogSource.Name)
                .Select(condition => new MemberDirectoryNameCondition(condition.Values[0], condition.Operator == FormCatalogOperators.EqualTo))],
            Roles = [.. Ids(conditions, MembersCatalogSource.Role)],
            Companies = [.. Ids(conditions, MembersCatalogSource.Company)],
            Active = [.. conditions.Where(condition => condition.Column == MembersCatalogSource.Active)
                .Select(condition => condition.Values[0] == "true")],
            ExcludedMemberId = filters.ExcludeRecipient ? excludedMemberId : null,
            ExcludedUserId = filters.ExcludeRecipient ? excludedUserId : null,
            Detail = filters.Detail switch
            {
                MembersCatalogSource.Role => MemberDirectoryDetail.Roles,
                MembersCatalogSource.Company => MemberDirectoryDetail.Companies,
                _ => MemberDirectoryDetail.None,
            },
            Descending = filters.Sort?.Descending ?? false,
        };
    }

    /// <summary>Las condiciones de «Contactos» en la consulta del canal: por etiqueta, sin distinguir mayúsculas.</summary>
    public static StructuredContactQuery ContactsQuery(CatalogFilters filters, int limit) =>
        ContactsQuery(filters, limit, filters?.SampleId);

    /// <summary>Igual que <see cref="ContactsQuery(CatalogFilters, int)"/> pero excluyendo al contacto destinatario si corresponde.</summary>
    public static StructuredContactQuery ContactsQuery(CatalogFilters filters, int limit, Guid? recipientContactId)
    {
        ArgumentNullException.ThrowIfNull(filters);
        return new StructuredContactQuery(limit)
        {
            Tags = [.. filters.Conditions.Where(condition => condition.Column == ContactsCatalogSource.Tags)
                .Select(condition => new StructuredContactTagCondition(condition.Values, condition.Operator == FormCatalogOperators.HasAny))],
            ExcludedContactId = filters.ExcludeRecipient ? recipientContactId : null,
            Descending = filters.Sort?.Descending ?? false,
        };
    }

    /// <summary>
    /// Una opción: el nombre como título, cortado con «…» si pasa los 30 caracteres (36), con el nombre entero en el detalle (11 y
    /// 21) delante de lo que se pidió mostrar. El detalle no pasa sus 300 caracteres.
    /// </summary>
    public static FormCatalogPreviewOption Option(string name, IReadOnlyList<string> details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var title = FormOptionTitle.From(name);
        var shown = details.Count == 0 ? null : string.Join(", ", details);
        var detail = title.IsCut ? (shown is null ? name.Trim() : name.Trim() + Separator + shown) : shown;
        return new FormCatalogPreviewOption(title.Text, Cut(detail));
    }

    private static string? Cut(string? detail)
    {
        if (detail is null || detail.Length <= FormsTextLimits.OptionDetail) return detail;
        var length = FormsTextLimits.OptionDetail - FormOptionTitle.Ellipsis.Length;
        if (char.IsHighSurrogate(detail[length - 1])) length--;
        return detail[..length].TrimEnd() + FormOptionTitle.Ellipsis;
    }

    private static IEnumerable<MemberDirectoryIdCondition> Ids(IReadOnlyList<CatalogCondition> conditions, string column) =>
        conditions.Where(condition => condition.Column == column).Select(condition => new MemberDirectoryIdCondition(
            [.. condition.Values.Select(value => Guid.Parse(value, CultureInfo.InvariantCulture))], condition.Operator == FormCatalogOperators.HasAny));
}
