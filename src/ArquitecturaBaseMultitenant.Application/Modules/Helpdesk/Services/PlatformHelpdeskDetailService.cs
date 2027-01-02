using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Resuelve la organización desde la bandeja y registra la apertura antes de leer los datos privados.</summary>
internal sealed class PlatformHelpdeskDetailService(PlatformHelpdeskAccessGuard access, PlatformActionGuard platform,
    IPlatformHelpdeskReader tickets, IHelpdeskRequestReader requests, IUserDisplayNameReader names, IStoredFileService files,
    TimeProvider clock, ILogger<PlatformHelpdeskDetailService> logger) : IPlatformHelpdeskDetailService
{
    public Task<Result<PlatformHelpdeskRequestDetailResponse>> GetAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<PlatformHelpdeskRequestDetailResponse>(logger, clock, "PlatformHelpdeskGet", () =>
            ReadAsync<PlatformHelpdeskRequestDetailResponse>(id, null, async (ticket, scope) =>
            {
                if (await requests.FindDetailAsync(id, scope, ct) is not { } detail)
                    return HelpdeskRequestErrors.NotFound;
                string? author = null;
                if (scope.AuthorId is { } authorId)
                    author = (await names.FindAsync([authorId], ct)).GetValueOrDefault(authorId);
                return new PlatformHelpdeskRequestDetailResponse(detail.Request with { RequestedBy = author },
                    detail.Description, detail.Origin, detail.Screen, detail.Captures, detail.Can,
                    ticket.OrganizationName, ticket.DeliveryState, ticket.JiraLink);
            }, ct));

    public Task<Result<StoredFileResponse>> CaptureAsync(Guid id, Guid fileId, StoredFileVariant variant, CancellationToken ct) =>
        OperationLog.RunAsync<StoredFileResponse>(logger, clock, "PlatformHelpdeskCapture", () =>
            ReadAsync(id, fileId, (ticket, _) => files.OpenAsync(HelpdeskCapture.Use,
                new StoredFileReadTarget(fileId, id, ticket.OrganizationId), variant, ct), ct));

    private async Task<Result<T>> ReadAsync<T>(Guid id, Guid? fileId,
        Func<PlatformHelpdeskRequestResponse, HelpdeskRequestScope, Task<Result<T>>> read, CancellationToken ct)
    {
        var actor = await access.CheckAsync(ct);
        if (actor.IsFailure) return actor.Error;
        if (id == Guid.Empty || fileId == Guid.Empty || await tickets.FindAsync(id, ct) is not { } ticket
            || ticket.Id != id) return HelpdeskRequestErrors.NotFound;

        var evidence = new SecurityEventChanges();
        evidence.AddSubject("helpdeskRequest", id);
        evidence.AddBoolean("helpdeskPrivate", null, ticket.IsPrivate);
        if (fileId is { } capture) evidence.AddSubject("helpdeskCapture", capture);
        var reason = HelpdeskTexts.Get(fileId is null ? "Platform.HelpdeskRequestReadReason" : "Platform.HelpdeskCaptureReadReason",
            CultureInfo.CurrentUICulture);
        var entered = await platform.EnterBusinessAsync(ticket.OrganizationId, reason, ct, PlatformPermissions.Helpdesk.Read, evidence);
        if (entered.IsFailure) return entered.Error.Type == ErrorType.NotFound ? HelpdeskRequestErrors.NotFound : entered.Error;
        using var lease = entered.Value;
        if (lease.OperatorId != actor.Value) return HelpdeskAccessGuard.Forbidden;
        Task<HelpdeskRequestAccessRow?> FindScopeAsync() => fileId is { } file
            ? requests.FindCaptureScopeAsync(id, file, ct)
            : requests.FindScopeAsync(id, ct);
        if (await FindScopeAsync() is not { Scope: var scope }
            || scope.TenantId != ticket.OrganizationId || (scope.Visibility == HelpdeskVisibility.Private) != ticket.IsPrivate)
            return HelpdeskRequestErrors.NotFound;

        var result = await read(ticket, scope);
        if (result.IsFailure) return result.Error;
        var transferred = false;
        try
        {
            // La retención retira primero la fila de la bandeja. La baja puede haber quitado al autor.
            // Un avance de la entrega o del estado no cambia quién lo ve: se muestra lo leído y la pantalla se actualiza después.
            if (await tickets.FindAsync(id, ct) is not { } latest || latest.OrganizationId != ticket.OrganizationId
                || latest.IsPrivate != ticket.IsPrivate
                || await FindScopeAsync() is not { Scope: var reread } || reread with { Status = scope.Status } != scope)
                return HelpdeskRequestErrors.NotFound;
            var current = await access.CheckAsync(ct);
            if (current.IsFailure || current.Value != actor.Value) return HelpdeskAccessGuard.Forbidden;
            transferred = true;
            return result;
        }
        finally
        {
            if (!transferred && result.Value is StoredFileResponse file)
                await file.Content.DisposeAsync();
        }
    }
}
