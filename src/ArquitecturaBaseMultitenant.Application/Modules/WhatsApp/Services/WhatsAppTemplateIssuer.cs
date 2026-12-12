using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Manda una plantilla a Meta, una variante por cada cuenta de WhatsApp de los números vigentes (de la organización o de
/// Plataforma), y la borra de ellas. Fuera de la transacción. Sin un número vigente no hay a qué cuenta mandarla (NumberRequired). Una
/// Marketing lleva el botón «No recibir más», en su idioma, para que el contacto se dé de baja.
/// </summary>
internal sealed class WhatsAppTemplateIssuer(IWhatsAppChannelReader channels, IWhatsAppTemplateClient client, IWhatsAppTokenProtector protector)
{
    internal async Task<Result<IReadOnlyList<WhatsAppIssuedTemplate>>> SubmitAsync(bool platform, WhatsAppTemplateBase template, CancellationToken ct)
    {
        var accounts = await channels.ListTemplateAccountsAsync(platform, ct);
        if (accounts.Count == 0) return WhatsAppErrors.TemplateNumberRequired;
        var submission = Submission(template);
        var issued = new List<WhatsAppIssuedTemplate>();
        Error? first = null;
        foreach (var account in accounts)
        {
            var created = await client.CreateAsync(account.WabaId, protector.Unprotect(account.ChannelId, account.EncryptedToken), submission, ct);
            if (created.IsSuccess) issued.Add(new(account.WabaId, created.Value));
            else first ??= created.Error;
        }
        // Basta con que la reciba una cuenta: las demás la tendrán pendiente hasta la próxima sincronización.
        return issued.Count > 0 ? issued : first!;
    }

    /// <summary>La borra de cada cuenta; separa las que Meta confirmó de las que quedaron pendientes de reintentar (KAN-306).</summary>
    internal async Task<WhatsAppTemplateRemoval> RemoveAsync(bool platform, string metaName, CancellationToken ct)
    {
        var accounts = await channels.ListTemplateAccountsAsync(platform, ct);
        var confirmed = new List<string>(accounts.Count);
        var pending = new List<string>();
        foreach (var account in accounts.DistinctBy(row => row.WabaId, StringComparer.Ordinal))
        {
            if (protector.TryUnprotect(account.ChannelId, account.EncryptedToken) is { } token
                && (await client.DeleteAsync(account.WabaId, token, metaName, ct)).IsSuccess)
                confirmed.Add(account.WabaId);
            else
                pending.Add(account.WabaId);
        }
        return new WhatsAppTemplateRemoval(confirmed, pending);
    }

    internal static WhatsAppTemplateSubmission Submission(WhatsAppTemplateBase template) =>
        Submission(template.MetaName, template.MetaLanguage, template.Category, template.Language, template.Body,
            template.Variables, template.SendsUnsubscribeButton, template.HeaderFormat);

    internal static WhatsAppTemplateSubmission Submission(WhatsAppTemplateRow template) =>
        Submission(template.MetaName, template.MetaLanguage, template.Category, template.Language, template.Body,
            template.Variables, template.HasUnsubscribeButton, template.HeaderFormat);

    private static WhatsAppTemplateSubmission Submission(string metaName, string metaLanguage, WhatsAppTemplateCategory category,
        string language, string body, IEnumerable<WhatsAppTemplateVariable> variables, bool sendsUnsubscribeButton, WhatsAppTemplateHeaderFormat? headerFormat) =>
        new(metaName, metaLanguage, category, body, [.. variables.Select(variable => variable.Example)],
            sendsUnsubscribeButton ? WhatsAppTexts.Get("Template.Unsubscribe.Button", language) : null)
        {
            HeaderFormat = headerFormat,
        };
}

internal sealed record WhatsAppIssuedTemplate(string WabaId, WhatsAppMetaTemplate Meta);

internal sealed record WhatsAppTemplateRemoval(IReadOnlyList<string> ConfirmedWabaIds, IReadOnlyList<string> PendingWabaIds);
