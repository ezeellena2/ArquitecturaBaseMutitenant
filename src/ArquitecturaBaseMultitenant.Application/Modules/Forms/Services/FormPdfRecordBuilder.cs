using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Services.Branding;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Reúne de una respuesta lo que su PDF necesita, con el diseño sellado y el membrete vigente.</summary>
internal sealed class FormPdfRecordBuilder(IFormRecordRepository records, IFormRecordReader reader, IFormCatalogReader catalogs,
    IFormRecordDocumentRepository documents, IMemberNoticeReader preferences,
    ITenantSettingsReader settings, OrganizationLetterheadBuilder organizations)
{
    public async Task<FormPdfRecord?> BuildAsync(FormRecord record, FormPdfDesignRevision? revision, CancellationToken ct)
    {
        var version = await records.GetVersionAsync(record.VersionId, ct);
        var form = await records.GetDefinitionAsync(record.DefinitionId, ct);
        if (version is null || form is null) return null;

        var query = new FormRecordQuery(form.Id, new HashSet<Guid> { version.Id }, null, null, new HashSet<Guid>(), false,
            new HashSet<Guid>(), new HashSet<Guid>(), null, null, [], FormRecordSort.Default);
        var detail = await reader.FindAsync(query, record.Id, ct);
        if (detail is null) return null;

        var questions = version.ReadQuestions();
        var design = revision is null ? FormPdfDesignPolicy.Default(version.Name, questions) : FormPdfDesignPolicy.Read(revision);
        var catalogIds = questions.Select(question => question.CatalogId).OfType<Guid>().Distinct().ToArray();
        var storedCatalogs = catalogIds.Length == 0 ? [] : await catalogs.ListEntryCatalogsAsync(catalogIds, ct);
        var summaries = storedCatalogs.ToDictionary(row => row.Catalog.Id, row => new FormRecordCatalogSummaryRow(
            row.Catalog.Id, row.Catalog.Name, row.Catalog.Source, row.Catalog.ValueType, []));
        // El documento traduce la etiqueta de un miembro borrado en el idioma de cada variante, no en el del consumidor.
        var shape = new FormRecordSchemaSourceRow(form.Id, version.Name, form.Prefix, version.Id,
            [new FormRecordVersionSnapshotRow(version.Id, version.Number, version.Name, version.QuestionsJson)], [],
            new Dictionary<Guid, FormRecordCatalogSummaryRow>());
        var schema = FormRecordColumnsBuilder.Build(shape, _ => questions);
        var values = FormRecordRowBuilder.BuildValues(schema, version.Id, detail.Values, detail.Files,
            detail.Record.HiddenFieldIds, detail.ItemValues);
        var brand = design.IncludeOrganizationHeader || design.UseBrandColor ? await organizations.BuildAsync(ct) : null;
        var approver = design.IncludeApprover ? await ApproverAsync(record.Id, ct) : null;
        return new FormPdfRecord(FormPdfDesignPolicy.WithBrandColor(design, brand), design.IncludeOrganizationHeader ? brand : null, FormRecord.FormatDisplayNumber(form.Prefix, record.Number), record.SubmittedAtUtc,
            await TimeZoneAsync(record, ct), questions, values, summaries, approver)
        { RecordId = record.Id };
    }

    private async Task<string?> ApproverAsync(Guid recordId, CancellationToken ct)
    {
        if (await documents.FindApproverAsync(recordId, ct) is not { } id) return null;
        return (await preferences.FindDocumentPreferencesAsync(id, ct))?.Name;
    }

    private async Task<string> TimeZoneAsync(FormRecord record, CancellationToken ct)
    {
        if (record.RespondentUserId is { } user && await preferences.FindDocumentPreferencesAsync(user, ct) is { } respondent)
            return respondent.TimeZoneId;
        return (await settings.FindCurrentAsync(ct))?.DefaultTimeZoneId
            ?? throw new InvalidOperationException("A form requires an organization.");
    }
}
