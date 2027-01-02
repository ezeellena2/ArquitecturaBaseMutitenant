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
                if (await requests.FindDetailAsync(id, scope, ct) is not { } detail) return null;
                string? author = null;
                if (scope.AuthorId is { } authorId)
                    author = (await names.FindAsync([authorId], ct)).GetValueOrDefault(authorId);
                return new PlatformHelpdeskRequestDetailResponse(detail.Request with { RequestedBy = author },
                    detail.Description, detail.Origin, detail.Screen, detail.Captures, detail.Can,
                    ticket.OrganizationName, ticket.DeliveryState, ticket.JiraLink);
            }, ct));

    public Task<Result<StoredFileResponse>> CaptureAsync(Guid id, Guid fileId, StoredFileVariant variant, CancellationToken ct) =>
        OperationLog.RunAsync<StoredFileResponse>(logger, clock, "PlatformHelpdeskCapture", () =>
            ReadAsync<StoredFileResponse>(id, fileId, async (ticket, _) => await files.OpenAsync(HelpdeskCapture.Use,
                new StoredFileReadTarget(fileId, id, ticket.OrganizationId), variant, ct), ct));

    // La entrega a Jira puede escribir el pedido justo entre la autorización y el detalle.
    private const int ReadAttempts = 5;

    private async Task<Result<T>> ReadAsync<T>(Guid id, Guid? fileId,
        Func<PlatformHelpdeskRequestResponse, HelpdeskRequestScope, Task<Result<T>?>> read, CancellationToken ct)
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
        return await ReadEnteredAsync(ticket, fileId, actor.Value, read, ct);
    }

    // «read» devuelve nulo si el pedido cambió desde que se leyó su alcance. Se relee con la misma entrada ya registrada.
    private async Task<Result<T>> ReadEnteredAsync<T>(PlatformHelpdeskRequestResponse ticket, Guid? fileId, Guid operatorId,
        Func<PlatformHelpdeskRequestResponse, HelpdeskRequestScope, Task<Result<T>?>> read, CancellationToken ct)
    {
        var id = ticket.Id;
        Task<HelpdeskRequestAccessRow?> FindScopeAsync() => fileId is { } file
            ? requests.FindCaptureScopeAsync(id, file, ct)
            : requests.FindScopeAsync(id, ct);
        HelpdeskRequestScope scope;
        Result<T>? result;
        var attempt = 0;
        do
        {
            if (attempt > 0 && await CheckSameOperatorAsync() is { } lost) return lost;
            if (await FindScopeAsync() is not { } row || row.Scope.TenantId != ticket.OrganizationId
                || (row.Scope.Visibility == HelpdeskVisibility.Private) != ticket.IsPrivate)
                return HelpdeskRequestErrors.NotFound;
            scope = row.Scope;
            result = await read(ticket, scope);
        }
        while (result is null && ++attempt < ReadAttempts);
        if (result is null) return HelpdeskRequestErrors.NotFound;
        if (result.IsFailure) return result.Error;
        var transferred = false;
        try
        {
            // La retención retira primero la fila de la bandeja. La baja puede haber quitado al autor.
            // En Plataforma el estado y la entrega no deciden quién lo ve. Si avanzaron, se muestra lo leído: la bandeja no recibe
            // avisos en vivo y lo nuevo aparece al volver a abrir el pedido.
            if (await tickets.FindAsync(id, ct) is not { } latest || latest.OrganizationId != ticket.OrganizationId
                || latest.IsPrivate != ticket.IsPrivate
                || await FindScopeAsync() is not { Scope: var reread } || reread with { Status = scope.Status } != scope)
                return HelpdeskRequestErrors.NotFound;
            if (await CheckSameOperatorAsync() is { } revoked) return revoked;
            transferred = true;
            return result;
        }
        finally
        {
            if (!transferred && result.Value is StoredFileResponse file)
                await file.Content.DisposeAsync();
        }

        async Task<Error?> CheckSameOperatorAsync()
        {
            var current = await access.CheckAsync(ct);
            return current.IsFailure || current.Value != operatorId ? HelpdeskAccessGuard.Forbidden : null;
        }
    }
}
