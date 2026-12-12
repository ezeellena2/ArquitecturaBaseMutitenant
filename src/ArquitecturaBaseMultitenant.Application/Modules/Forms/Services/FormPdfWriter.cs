using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormPdfWriter(IFormRecordDocumentRepository documents, IFormPdfDesignRepository designs,
    FormPdfRecordBuilder records, FormPdfIssuer issuer, FormPdfPrivacyGuard privacy, ICultureCatalog cultureCatalog,
    StoredFileWriter files, TimeProvider clock) : IFormActionEffect
{
    private static readonly FormActionOutcome Missing = new(FormActionExecutionState.Failed, "Forms.Execution.NoPdf");
    public FormRuleActionKind Kind => FormRuleActionKind.BuildPdf;

    public async Task<IFormPreparedAction> PrepareAsync(FormActionContext context, CancellationToken ct)
    {
        var cultures = await SupportedCultures.LoadAsync(cultureCatalog, ct);
        if ((await documents.ListByExecutionAsync(context.Execution.Id, ct)).Count > 0)
            return new ExistingPdf(documents, cultures.Codes);

        var revision = await designs.FindCurrentAsync(context.Record.DefinitionId, ct);
        var source = await records.BuildAsync(context.Record, revision, ct);
        if (source is null) return new ExistingPdf(documents, cultures.Codes);

        var includedLocation = await privacy.AllowsAsync(context.Record.LocationAccountId, ct);
        var prepared = await issuer.IssueAsync(source, cultures.Codes, includedLocation, ct);
        var attribution = prepared.HasLocation ? context.Record.LocationAccountId : null;
        return new PreparedPdf(this, privacy, source.TimeZoneId, revision?.Id, attribution, cultures.Codes, prepared.Files);
    }

    public async Task<IFormPreparedAction> ReconcileAsync(FormActionContext context, CancellationToken ct) =>
        new ExistingPdf(documents, (await SupportedCultures.LoadAsync(cultureCatalog, ct)).Codes);

    private async Task<Guid> DefaultDesignAsync(Guid formId, DateTime utc, CancellationToken ct)
    {
        // La revisión cero no reemplaza el diseño editable. Todas las copias por defecto comparten su vínculo.
        await designs.LockDefaultAsync(formId, ct);
        var saved = await designs.FindDefaultAsync(formId, ct);
        if (saved is not null) return saved.Id;
        var initial = FormPdfDesignRevision.Seal(formId, 0, FormPdfDesignPolicy.Write(FormPdfDesignPolicy.Default(string.Empty, [])),
            Guid.Empty, utc);
        designs.Add(initial);
        return initial.Id;
    }

    private async Task<FormActionOutcome> LinkAsync(FormRecord record, FormActionExecution execution, string timeZoneId,
        Guid? designId, Guid? attribution, IReadOnlyList<string> cultures, IReadOnlyList<(string Culture, VerifiedFile File)> candidates,
        Action markLinked, CancellationToken ct)
    {
        var existing = await documents.ListByExecutionAsync(execution.Id, ct);
        if (existing.Count != 0) return HasCultures(existing, cultures) ? FormActionOutcome.Done : Missing;
        if (candidates.Count != cultures.Count) return Missing;
        if (attribution is not null && record.LocationAccountId != attribution)
            return FormActionOutcome.NotApplicable;

        var utc = clock.GetUtcNow().UtcDateTime;
        var revision = designId ?? await DefaultDesignAsync(record.DefinitionId, utc, ct);
        foreach (var candidate in candidates)
        {
            var file = files.Add(candidate.File);
            documents.Add(FormRecordDocument.Create(record.Id, execution.Id, revision, file.Id, candidate.Culture, timeZoneId, attribution, utc));
        }
        markLinked();
        return FormActionOutcome.Done;
    }

    private static bool HasCultures(IReadOnlyList<FormRecordDocument> documents, IReadOnlyList<string> cultures) =>
        cultures.All(culture => documents.Any(document => document.Culture == culture));

    private sealed class ExistingPdf(IFormRecordDocumentRepository documents, IReadOnlyList<string> cultures) : IFormPreparedAction
    {
        public async Task<FormActionOutcome> ApplyAsync(FormRecord record, FormActionExecution execution, CancellationToken ct) =>
            HasCultures(await documents.ListByExecutionAsync(execution.Id, ct), cultures) ? FormActionOutcome.Done : Missing;
    }

    private sealed class PreparedPdf(FormPdfWriter owner, FormPdfPrivacyGuard privacy, string timeZoneId, Guid? designId, Guid? attribution,
        IReadOnlyList<string> cultures, IReadOnlyList<(string Culture, VerifiedFile File)> candidates) : IFormPreparedAction
    {
        private bool _linked;
        private bool _locationAllowed;

        // La baja toma primero identidad y después respuesta. La guarda usa ese mismo orden.
        public async Task LockAsync(CancellationToken ct) => _locationAllowed = await privacy.LockAllowsAsync(attribution, ct);

        public Task<FormActionOutcome> ApplyAsync(FormRecord record, FormActionExecution execution, CancellationToken ct) =>
            _locationAllowed
                ? owner.LinkAsync(record, execution, timeZoneId, designId, attribution, cultures, candidates, () => _linked = true, ct)
                : Task.FromResult(FormActionOutcome.NotApplicable);

        public Task FinishAsync(FormActionCommitStatus status) => owner.FinishAsync(candidates, status, _linked);
    }

    private Task FinishAsync(IReadOnlyList<(string Culture, VerifiedFile File)> candidates, FormActionCommitStatus status, bool linked) =>
        status == FormActionCommitStatus.Unknown ? Task.CompletedTask : issuer.CloseAsync(candidates, status == FormActionCommitStatus.Applied && linked);
}
