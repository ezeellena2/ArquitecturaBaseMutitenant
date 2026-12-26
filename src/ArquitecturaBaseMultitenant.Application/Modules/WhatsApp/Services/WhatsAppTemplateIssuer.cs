using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using Microsoft.Extensions.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Primer intento y reentrega comparten la misma reserva y el mismo cierre por variante.</summary>
internal sealed partial class WhatsAppTemplateIssuer(IWhatsAppTemplateOperationService operations,
    IWhatsAppTemplateReader templates, IWhatsAppTemplateClient client, IWhatsAppTokenProtector protector, WhatsAppModulePolicy module,
    ITenantContext tenant, TimeProvider clock, ILogger<WhatsAppTemplateIssuer> logger)
{
    /// <summary>
    /// Lo que tiene un alta desde que sale hacia Meta hasta que queda guardada: con un PDF son tres pedidos de hasta 30 s (abrir la
    /// subida, subirlo y crear), y el margen para guardar. No la corta la copia que se apaga ni la que pierde su turno, y entra en su
    /// reserva (<see cref="WhatsAppTemplateOperationWriter.RecoveryDelay"/>).
    /// </summary>
    internal static readonly TimeSpan CreationTimeout = TimeSpan.FromSeconds(100);

    internal async Task<Result> SubmitAsync(IReadOnlyList<(WhatsAppTemplateAccountRow Account, Guid Id)> requests, CancellationToken ct)
    {
        Error? first = null;
        var accepted = false;
        foreach (var (account, id) in requests)
        {
            var result = await ExecuteAsync(account, id, false, ct);
            if (result.IsSuccess) accepted = true;
            else first ??= result.Error;
        }
        return accepted || first is null ? Result.Success() : first;
    }

    internal async Task<Result> SubmitMissingAsync(WhatsAppTemplateAccountRow account, CancellationToken ct)
    {
        Error? first = null;
        var pending = await templates.ListOperationsAsync(account.WabaId, account.ChannelId, tenant.TenantId, ct);
        foreach (var id in pending)
        {
            var result = await ExecuteAsync(account, id, true, ct);
            if (result.IsFailure) first ??= result.Error;
        }
        var missing = await templates.ListMissingInAccountAsync(tenant.TenantId is null, account.WabaId, ct);
        foreach (var template in missing)
        {
            var request = await operations.RequestAsync(account, template, ct);
            if (request.IsFailure) first ??= request.Error;
            else if (request.Value is { } id)
            {
                var result = await ExecuteAsync(account, id, false, ct);
                if (result.IsFailure) first ??= result.Error;
            }
        }
        return first is null ? Result.Success() : first;
    }

    internal async Task<Result> ExecuteAsync(WhatsAppTemplateAccountRow account, Guid id, bool recovery, CancellationToken ct)
    {
        if (tenant.TenantId.HasValue && !await module.IsCurrentEnabledAsync(ct)) return Result.Success();
        var claim = await operations.BeginAsync(account, id, ct);
        if (claim.IsFailure) return claim.Error;
        if (claim.Value is not { } op) return Result.Success();
        if (protector.TryUnprotect(account.ChannelId, account.EncryptedToken) is not { } token)
            return await FailedAsync(account, id, op, WhatsAppErrors.NumberMetaRejected("190"), ct);
        if (recovery || op.Interrupted)
        {
            var resolved = await ReconcileAsync(account, id, op, token, ct);
            if (resolved is not null) return resolved;
        }
        if (tenant.TenantId.HasValue && !await module.IsCurrentEnabledAsync(ct))
            return await operations.FinishAsync(account, id, null, null, true, ct);
        var confirmed = await operations.ConfirmAsync(account, id, op, ct);
        if (confirmed.IsFailure || !confirmed.Value) return confirmed;
        if (op.DeleteId is { } deleteId)
        {
            var deleted = await client.DeleteAsync(account.WabaId, token, op.MetaName, deleteId, ct);
            if (deleted.IsFailure) return await FailedAsync(account, id, op, deleted.Error, ct);
            return await operations.FinishAsync(account, id, null, null, false, ct);
        }
        // Cortada a la mitad, la vuelta siguiente la encontraría en Meta sin poder acreditar que es nuestra, y quedaría en revisión.
        ct.ThrowIfCancellationRequested();
        using var creation = new CancellationTokenSource(CreationTimeout, clock);
        var created = await client.CreateAsync(account.WabaId, token, op.Submission!, creation.Token);
        if (created.IsFailure)
        {
            if (created.Error.Code == WhatsAppErrors.TemplateNameTakenCode && op.Interrupted
                && await ReconcileAsync(account, id, op, token, creation.Token) is { } reconciled) return reconciled;
            return await FailedAsync(account, id, op, created.Error, creation.Token);
        }
        return await operations.FinishAsync(account, id, created.Value, null, false, creation.Token);
    }

    private async Task<Result?> ReconcileAsync(WhatsAppTemplateAccountRow account, Guid id, WhatsAppTemplateOperation op,
        string token, CancellationToken ct)
    {
        var list = await client.ListAsync(account.WabaId, token, ct);
        if (list.IsFailure) return await FailedAsync(account, id, op, list.Error, ct);
        var matches = list.Value.Where(item => item.MetaName == op.MetaName
            && WhatsAppTemplateBase.ToMetaLanguage(item.MetaLanguage) == op.MetaLanguage).ToArray();
        if (op.DeleteId is { } target)
        {
            if (matches.Length == 0) return await operations.FinishAsync(account, id, null, null, false, ct);
            if (matches.Length != 1 || matches[0].MetaTemplateId != target)
                return await operations.FinishAsync(account, id, matches.Length == 1 ? matches[0] : null, "identity_changed", false, ct);
        }
        else if (matches.Length > 0)
        {
            // El catálogo no acredita quién hizo el POST. Incluso todos los componentes idénticos pueden ser ajenos.
            return await operations.FinishAsync(account, id, matches[0], "ownership_unconfirmed", false, ct);
        }
        return null;
    }

    private async Task<Result> FailedAsync(WhatsAppTemplateAccountRow account, Guid id, WhatsAppTemplateOperation op, Error error, CancellationToken ct)
    {
        var code = error.Metadata?.GetValueOrDefault("metaCode") as string ?? error.Code;
        LogFailed(logger, op.TemplateId, account.ChannelId, op.DeleteId is null ? "created" : "deleted", code);
        var invalid = WhatsAppMetaErrors.IsTokenInvalid(error);
        var retry = invalid || code is "network" or "timeout" or "unavailable" or "invalid_response" or "incomplete_list"
            or "http" or "131000" or "1" or "2" or "4" or "17" or "429";
        await operations.FinishAsync(account, id, null, retry ? null : code, retry, ct);
        if (invalid) await operations.ReconnectAsync(account, ct);
        return error;
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "WhatsApp template {TemplateId} on number {ChannelId} could not be {Action} in Meta ({MetaCode})")]
    private static partial void LogFailed(ILogger logger, Guid templateId, Guid channelId, string action, string metaCode);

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
