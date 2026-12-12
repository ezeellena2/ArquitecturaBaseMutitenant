using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Arma el aviso sin valores de la respuesta, en el idioma de su autor o el de la organización.</summary>
internal sealed class FormActionStallNotifier(IFormRecordRepository records, IAccountCultureReader accounts,
    ITenantSettingsReader settings, ICultureCatalog cultures)
{
    internal static StructuredRecipient? Recipient(FormRecord record) =>
        record.RespondentUserId is { } member ? StructuredRecipient.Member(member)
        : record.RespondentContactId is { } contact ? StructuredRecipient.Contact(contact) : null;

    internal async Task<StructuredActionMessage?> BuildAsync(Guid executionId, FormRecord record, StructuredRecipient recipient,
        string? accountCulture, CancellationToken ct)
    {
        var definition = await records.GetDefinitionAsync(record.DefinitionId, ct);
        var version = await records.GetVersionAsync(record.VersionId, ct);
        if (definition is null || version is null) return null;

        var culture = recipient.UserId is { } userId ? await accounts.FindByUserIdAsync(userId, ct) : accountCulture;
        culture ??= (await settings.FindCurrentAsync(ct))?.DefaultCulture;
        var profile = await new CultureProfiles(cultures).LoadAsync(culture, ct);
        var number = FormRecord.FormatDisplayNumber(definition.Prefix, record.Number);
        var text = DisplayFormatter.FormatResource(FormsTexts.Get("Forms.Execution.StallNotice", profile), profile, number, version.Name);
        return new StructuredActionMessage(NoticeId(executionId), recipient, text, Notice: new StructuredActionNotice(version.Name, Stalled: true));
    }

    internal static Guid NoticeId(Guid executionId) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"form-action-stalled:{executionId:N}")).AsSpan(0, 16));
}
