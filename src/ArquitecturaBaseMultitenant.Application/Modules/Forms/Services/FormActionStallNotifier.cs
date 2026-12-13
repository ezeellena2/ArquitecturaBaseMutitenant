using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma el aviso de una regla frenada sin valores de la respuesta, en el idioma de su autor o el de la organización, y lo encola
/// en el outbox del canal dentro de la transacción del turno. Sale como mucho uno por ejecución.
/// </summary>
internal sealed class FormActionStallNotifier(IFormRecordRepository records, IAccountCultureReader accounts,
    ITenantSettingsReader settings, ICultureCatalog cultures, IStructuredRecordActionChannel channel, TimeProvider clock)
{
    /// <summary>
    /// El aviso para quien cargó la respuesta, sin transacción, o null si no tiene chat o su ventana está cerrada: en ese caso
    /// la ejecución se marca avisada igual, sin mandar nada.
    /// </summary>
    internal async Task<StructuredActionMessage?> PrepareAsync(Guid executionId, FormRecord record, CancellationToken ct)
    {
        if (Recipient(record) is not { } recipient) return null;
        var reach = await channel.GetReachAsync(recipient, ct);
        return reach.HasChat && reach.WindowOpenUntilUtc > clock.GetUtcNow().UtcDateTime
            ? await BuildAsync(executionId, record, recipient, reach.AccountCulture, ct)
            : null;
    }

    /// <summary>
    /// Encola el aviso preparado si quien cargó la respuesta sigue siendo el mismo. Solo participa del outbox transaccional:
    /// si falla, lanza y la transacción no marca la ejecución avisada.
    /// </summary>
    internal async Task SendAsync(StructuredActionMessage? notice, FormRecord currentRecord, CancellationToken ct)
    {
        if (notice is null || Recipient(currentRecord) != notice.Recipient) return;
        var queued = await channel.SendAsync(notice, ct);
        if (queued.IsFailure && queued.Error.Code is not (StructuredActionErrors.WindowClosedCode or StructuredActionErrors.NoConversationCode))
            throw Invariant.Broken("The form stall notice was not queued.");
    }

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
