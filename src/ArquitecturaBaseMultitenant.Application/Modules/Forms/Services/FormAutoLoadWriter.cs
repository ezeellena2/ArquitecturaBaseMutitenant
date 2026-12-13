using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormAutoLoadWriter(FormRecordWriter records, FormRecordFileWriter files, IFormDocumentCaptureFileReader originals,
    IStructuredRecordActionChannel channel, IAccountCultureReader accounts, ITenantSettingsReader settings, ICultureCatalog cultures,
    FormDocumentNoticeIssuer liveNotices)
{
    internal async Task<Result> WriteAsync(PreparedFormAutoLoad work, DateTime nowUtc, CancellationToken ct)
    {
        FormDocumentCaptureFileRow? attachment = null;
        if (work.Capture.SourceAttachmentFieldId is { } field)
        {
            attachment = await originals.FindAsync(work.Document.Id, work.Document.FileId, field, ct);
            if (attachment is null) return FormDocumentErrors.NotFound;
        }

        var result = await records.WriteAsync(new FormRecordWriteRequest(work.Capture)
        {
            AutomaticDocument = new(work.Document, attachment, work.Signature),
        }, nowUtc, ct);
        if (result.IsFailure) return result.Error;
        var outcome = result.Value;
        var attached = await files.AddWithOriginalAsync(outcome, work.MaxFileBytes, [], ct);
        if (attached.IsFailure) return attached;
        var snapshot = outcome.Snapshot;

        var recipient = work.Capture.Respondent;
        var culture = recipient.UserId is { } user ? await accounts.FindByUserIdAsync(user, ct) : work.AccountCulture;
        culture ??= (await settings.FindCurrentAsync(ct))?.DefaultCulture;
        var profile = await new CultureProfiles(cultures).LoadAsync(culture, ct);
        var number = FormRecord.FormatDisplayNumber(snapshot.Prefix, snapshot.Number);
        var text = DisplayFormatter.FormatResource(FormsTexts.Get("Forms.Document.AutoLoadedNotice", profile), profile, number);
        var notice = await channel.SendAsync(new StructuredActionMessage(snapshot.RecordId, recipient, text) { DocumentOrigin = work.Origin }, ct);
        if (notice.IsFailure) return notice.Error;
        liveNotices.Add();
        return Result.Success();
    }
}
