using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Revalida la membresía después del bloqueo y antes de entregar las preferencias propias.</summary>
internal sealed class HelpdeskNoticeSettingsService(HelpdeskAccessGuard access, IHelpdeskNoticeSettingsRepository repository,
    IUnitOfWork unitOfWork, IRequestValidator validator, TimeProvider clock, ILogger<HelpdeskNoticeSettingsService> logger)
    : IHelpdeskNoticeSettingsService
{
    public Task<Result<HelpdeskNoticePreferencesResponse>> GetAsync(Guid? requestId, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskNoticePreferencesResponse>(logger, clock, "HelpdeskNoticeGet", async () =>
        {
            var actor = await access.CheckRequesterAsync(ct);
            if (actor.IsFailure) return actor.Error;
            var row = await repository.ReadAsync(actor.Value, requestId, false, ct);
            if (row is null || requestId.HasValue && !row.MuteVersion.HasValue ||
                !await StillAllowedAsync(actor.Value, ct)) return HelpdeskRequestErrors.NotFound;
            return requestId.HasValue ? row : row with { MutedUntilUtc = null, MuteVersion = null };
        });

    public Task<Result<HelpdeskNoticePreferencesResponse>> UpdateAsync(UpdateHelpdeskNoticePreferencesRequest request,
        CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskNoticePreferencesResponse>(logger, clock, "HelpdeskNoticeUpdate", async () =>
        {
            var actor = await access.CheckRequesterAsync(ct);
            if (actor.IsFailure) return actor.Error;
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var choices = new HelpdeskNoticeChoices(request.Reply!.Value, request.Resolution!.Value, request.Reopening!.Value);
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<Change>>(async token =>
            {
                var row = await repository.ReadAsync(actor.Value, null, true, token);
                if (row is null || !await StillAllowedAsync(actor.Value, token)) return HelpdeskRequestErrors.NotFound;
                if (row.Version != request.Version) return RequestErrors.ConcurrencyConflict;
                if ((!row.WhatsappAvailable || !row.PhoneVerified) && (choices.Reply && !row.Reply ||
                    choices.Resolution && !row.Resolution || choices.Reopening && !row.Reopening))
                    return RequestErrors.InvalidRequest;
                return new Change(row, repository.SetChoices(actor.Value, choices));
            }, CommitPolicy.OnSuccess, ct);
            if (saved.IsFailure) return saved.Error;
            if (!await StillAllowedAsync(actor.Value, ct)) return HelpdeskRequestErrors.NotFound;
            return saved.Value.Row with
            {
                Reply = choices.Reply,
                Resolution = choices.Resolution,
                Reopening = choices.Reopening,
                Version = saved.Value.Entity.Version,
                MutedUntilUtc = null,
                MuteVersion = null
            };
        });

    public Task<Result> MuteAsync(Guid requestId, MuteHelpdeskRequest request, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskNoticeMute", async () =>
        {
            var actor = await access.CheckRequesterAsync(ct);
            if (actor.IsFailure) return actor.Error;
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (request.UntilUtc is { Kind: not DateTimeKind.Utc }) return RequestErrors.InvalidRequest;
            return await unitOfWork.ExecuteInTransactionAsync<Result>(async token =>
            {
                var row = await repository.ReadAsync(actor.Value, requestId, true, token);
                if (row?.MuteVersion is null || !await StillAllowedAsync(actor.Value, token)) return HelpdeskRequestErrors.NotFound;
                if (row.MuteVersion != request.Version) return RequestErrors.ConcurrencyConflict;
                if (request.UntilUtc <= clock.GetUtcNow().UtcDateTime) return RequestErrors.InvalidRequest;
                repository.SetMute(actor.Value, requestId, request.UntilUtc);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });

    private async Task<bool> StillAllowedAsync(HelpdeskMemberAccess actor, CancellationToken ct)
    {
        var current = await access.CheckRequesterAsync(ct);
        return current.IsSuccess && actor.SamePeriod(current.Value);
    }

    private sealed record Change(HelpdeskNoticePreferencesResponse Row, IVersioned Entity);
}
