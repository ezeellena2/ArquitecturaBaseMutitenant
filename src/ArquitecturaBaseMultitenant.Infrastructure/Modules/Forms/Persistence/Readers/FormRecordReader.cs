using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>
/// Lee las respuestas de un formulario de la organización activa (E15, B4): lo que arma el esquema de columnas y una página de la
/// planilla con <see cref="FormRecordQueryFilters"/>, la función de filtros y orden que comparten las vistas de la etapa. Los conteos
/// de «Filtros» (B6) están en <c>FormRecordReader.Facets.cs</c>, y el detalle y la navegación (B7), en <c>FormRecordReader.Detail.cs</c>.
/// </summary>
internal sealed partial class FormRecordReader(ApplicationDbContext context, ITenantContext tenantContext) : IFormRecordReader, IFormRecordCardFileReader
{
    // La única proyección de una respuesta a su fila de la planilla: la usan la página (en SQL) y el detalle (en memoria).
    private static readonly Expression<Func<FormRecord, FormRecordPageRow>> PageRow = record => new FormRecordPageRow(record.Id,
        record.VersionId, record.Number, record.SubmittedAtUtc, record.Channel, record.RespondentKind, record.RespondentUserId,
        record.RespondentContactId, record.RespondentCompanyIds) { HiddenFieldIds = record.HiddenFieldIds };

    // Compilada una vez y en este archivo, después de PageRow: entre archivos parciales, el orden de los campos estáticos no está fijo.
    private static readonly Func<FormRecord, FormRecordPageRow> ToPageRow = PageRow.Compile();

    public async Task<FormRecordSchemaSourceRow?> FindSchemaSourceAsync(Guid formId, CancellationToken ct, Guid? ownRespondentUserId = null)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var ownRecords = context.Set<FormRecord>().AsNoTracking().Where(record => record.TenantId == tenantId
            && record.DefinitionId == formId && record.RespondentUserId == ownRespondentUserId);
        var header = await (from form in context.Set<FormDefinition>().AsNoTracking()
                            where form.TenantId == tenantId && form.Id == formId
                            join state in context.Set<FormDefinitionState>().AsNoTracking().Where(row => row.TenantId == tenantId)
                                on form.Id equals state.DefinitionId into states
                            from state in states.DefaultIfEmpty()
                            where ownRespondentUserId == null || state.ActiveVersionId != null
                                && (state.DeactivatedAtUtc == null || ownRecords.Any())
                            select new { form.Name, form.Prefix, state.ActiveVersionId, state.DeactivatedAtUtc,
                                ActiveAudience = context.Set<FormVersion>().Where(version => version.TenantId == tenantId
                                    && version.Id == state.ActiveVersionId).Select(version => (FormAudience?)version.Audience).FirstOrDefault() })
            .SingleOrDefaultAsync(ct);
        if (header is null) return null;

        // Solo las versiones que llegaron a publicarse: una publicación fallida deja su versión sellada pero sin respuestas, y sus
        // preguntas no son columnas.
        var versions = await (from version in context.Set<FormVersion>().AsNoTracking()
                              where version.TenantId == tenantId && version.DefinitionId == formId
                              where context.Set<FormPublication>().Any(publication => publication.TenantId == tenantId
                                  && publication.VersionId == version.Id && publication.State == FormPublicationState.Published)
                              where ownRespondentUserId == null || version.Id == header.ActiveVersionId
                                  || ownRecords.Any(record => record.VersionId == version.Id)
                              orderby version.Number
                              select new FormRecordVersionSnapshotRow(version.Id, version.Number, version.Name, version.QuestionsJson))
            .ToListAsync(ct);

        var sealedFields = await context.Set<FormRecordCatalogField>().AsNoTracking()
            .Where(field => field.TenantId == tenantId && field.DefinitionId == formId)
            .OrderBy(field => field.FieldId).ThenBy(field => field.Position)
            .Select(field => new FormRecordSealedCatalogFieldRow(field.FieldId, field.CatalogFieldId, field.Key, field.Name, field.Type,
                field.Position))
            .ToListAsync(ct);

        return new FormRecordSchemaSourceRow(formId, header.Name, header.Prefix, header.ActiveVersionId, versions, sealedFields,
            await CatalogsAsync(tenantId, [.. versions.Select(version => version.Id)], ct))
        {
            DeactivatedAtUtc = header.DeactivatedAtUtc,
            ActiveAudience = header.ActiveAudience,
        };
    }

    public async Task<FormRecordPageResponse> SearchAsync(FormRecordQuery query, PagedRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(page);
        if (query.VersionIds.Count == 0) return new FormRecordPageResponse(PagedResult.Empty<FormRecordPageRow>(page), []);

        var tenantId = tenantContext.RequiredTenantId;
        var rows = await FormRecordQueryFilters.Filter(context, tenantId, query)
            .Order(context, tenantId, query.Sort)
            .Select(PageRow)
            .ToPagedResultAsync(page, ct);
        if (rows.Items.Count == 0) return new FormRecordPageResponse(rows, []);

        Guid[] ids = [.. rows.Items.Select(row => row.Id)];
        return new FormRecordPageResponse(rows, await ValuesAsync(tenantId, ids, ct))
        {
            Files = await FilesAsync(tenantId, ids, ct),
        };
    }

    // Los valores de esas respuestas, en el orden en que se muestran: por respuesta, pregunta y posición.
    private async Task<IReadOnlyList<FormRecordValueRow>> ValuesAsync(Guid tenantId, Guid[] recordIds, CancellationToken ct) =>
        await context.Set<FormRecordValue>().AsNoTracking()
            .Where(answer => answer.TenantId == tenantId && recordIds.Contains(answer.RecordId))
            .OrderBy(answer => answer.RecordId).ThenBy(answer => answer.FieldId).ThenBy(answer => answer.Position)
            .Select(answer => new FormRecordValueRow(answer.RecordId, answer.FieldId, answer.Position, answer.Type, answer.TextValue,
                answer.NumberValue, answer.DateValue, answer.BoolValue, answer.ChoiceId, answer.ChoiceLabel, answer.CatalogId,
                answer.ChoiceCode, answer.ChoiceDetail, answer.ChoiceValue, answer.ChoiceFields, answer.Currency))
            .ToListAsync(ct);

    // Los ids vienen de una sola respuesta o de un lote acotado de Excel. No se consulta una vez por ítem ni por respuesta.
    private async Task<IReadOnlyList<FormRecordRowValueRow>> ListRowValuesByRecordIdsAsync(Guid tenantId, Guid[] recordIds,
        CancellationToken ct) => await FormRecordQueryFilters.ItemValues(context, tenantId)
        .Where(value => recordIds.Contains(value.RecordId))
        .Select(value => new FormRecordRowValueRow(value.BlockFieldId, value.RowPosition,
            new FormRecordValueRow(value.RecordId, value.FieldId, 0, value.Type, value.TextValue, value.NumberValue,
                value.DateValue, value.BoolValue, value.ChoiceId, value.ChoiceLabel, value.CatalogId, value.ChoiceCode,
                value.ChoiceDetail, value.ChoiceValue, value.ChoiceFields, value.Currency)))
        .ToListAsync(ct);

    // Los catálogos que usan las preguntas de las versiones publicadas, con sus campos (los activos y los quitados). Las claves salen
    // del jsonb en la base: el JSON de cada versión lo lee una sola vez el armado de columnas (precisión 1).
    private async Task<IReadOnlyDictionary<Guid, FormRecordCatalogSummaryRow>> CatalogsAsync(Guid tenantId, Guid[] versionIds,
        CancellationToken ct)
    {
        if (versionIds.Length == 0) return new Dictionary<Guid, FormRecordCatalogSummaryRow>();
        var used = context.Database.SqlQuery<Guid>($"""
            SELECT DISTINCT (q ->> 'catalogId')::uuid AS "Value"
            FROM tenant."FormVersions" AS v
            CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(v."Questions") = 'array' THEN v."Questions" ELSE '[]'::jsonb END) AS q
            WHERE v."TenantId" = {tenantId} AND v."Id" = ANY({versionIds}) AND q ->> 'catalogId' IS NOT NULL
            """);

        var catalogs = await context.Set<FormCatalog>().AsNoTracking()
            .Where(catalog => catalog.TenantId == tenantId && used.Contains(catalog.Id))
            .Select(catalog => new { catalog.Id, catalog.Name, catalog.Source, catalog.ValueType, catalog.FieldsJson })
            .ToListAsync(ct);
        return catalogs.ToDictionary(catalog => catalog.Id, catalog => new FormRecordCatalogSummaryRow(catalog.Id, catalog.Name,
            catalog.Source, catalog.ValueType, FormCatalogField.ListFromJson(catalog.FieldsJson)));
    }
}
