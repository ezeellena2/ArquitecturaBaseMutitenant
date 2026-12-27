using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>La grabación guardada, y si este pedido la guardó o ya estaba.</summary>
internal sealed record AssistantAudioSaved(AssistantAudio Audio, bool Retained);

/// <summary>La vida de una grabación: guardarla con su cobro reservado, transcribirla una sola vez, nombrarla en una consulta y sacarla.</summary>
internal sealed class AssistantAudioWriter(IAssistantAudioRepository audio, IStoredFileReader files, StoredFileWriter stored,
    AssistantSnapshotPrivacyGuard privacy, AssistantLimitGuard limits, AssistantUsageWriter usage,
    IMessageQueue queue, TimeProvider clock, IOptions<AssistantOptions> options)
{
    internal async Task<Result<AssistantAudioSaved>> SaveAsync(Guid requestId, Guid owner, VerifiedFile file,
        AssistantFinanceAdmission? finance, CancellationToken ct)
    {
        await audio.LockRequestAsync(requestId, ct);
        if (await audio.FindAsync(requestId, true, ct) is { } previous)
        {
            if (previous.OwnerUserId != owner || await files.FindActiveAsync(AssistantAudio.FileUse, previous.FileId, ct) is not { } retained)
                return AssistantAudioErrors.NotFound;
            if (!string.Equals(retained.Sha256, file.Sha256, StringComparison.Ordinal)) return AssistantAudioErrors.RequestConflict;
            return new AssistantAudioSaved(previous, false);
        }

        if (finance is null || finance.Binding.UserId != owner || finance.Binding.ScopeTenantId != file.OrganizationId)
            return AssistantAudioErrors.NotFound;
        var reserved = await limits.ReserveAsync(finance, ct);
        if (reserved.IsFailure) return reserved.Error;
        var now = clock.GetUtcNow().UtcDateTime;
        var original = stored.Add(file);
        // Una caída antes de BeginAsync puede demorar la reentrega hasta vencer la reserva de transporte.
        // Se admite un relevo, sin prorrogar el plazo al reintentar ni cambiar el ID de cobro.
        var deadline = now + AssistantQueuedMessageContributor.ExecutionTimeout(options.Value) + options.Value.TurnTimeout;
        var row = AssistantAudio.Create(finance.OperationId, requestId, owner, original.Id, finance.Price.ProviderModelId, now, deadline);
        audio.Add(row);
        await queue.SendAsync(new TranscribeAssistantAudio(file.OrganizationId, requestId), ct);
        return new AssistantAudioSaved(row, true);
    }

    internal async Task<Result<AssistantAudio?>> BeginAsync(AssistantAudio snapshot, CancellationToken ct)
    {
        var visible = await privacy.LockAsync(snapshot.OwnerUserId, [], ct);
        var row = await audio.FindAsync(snapshot.RequestId, true, ct);
        if (row is null || row.Id != snapshot.Id || row.State != AssistantAudioState.Pending)
            return Result.Success<AssistantAudio?>(null);

        var now = clock.GetUtcNow().UtcDateTime;
        if (visible.IsFailure || row.CallStartedAtUtc is not null || row.DeadlineAtUtc <= now)
        {
            var released = await FinishLockedAsync(row, new(null, null, null), ct);
            return released.IsFailure ? released.Error : Result.Success<AssistantAudio?>(null);
        }

        var call = await usage.BeginCallAsync(Binding(row), row.Id, 1, false, ct);
        if (call.IsFailure) return call.Error;
        if (!call.Value.IsNew) return AssistantAudioErrors.NotReady;
        row.Begin(now);
        return row;
    }

    internal async Task<Result> FinishAsync(AssistantAudio snapshot, AssistantChannelProviderResponse result, CancellationToken ct)
    {
        var visible = await privacy.LockAsync(snapshot.OwnerUserId, [], ct);
        var row = await audio.FindAsync(snapshot.RequestId, true, ct);
        if (visible.IsFailure) result = result with { Text = null };
        return row is null || row.Id != snapshot.Id || row.State != AssistantAudioState.Pending
            ? Result.Success() : await FinishLockedAsync(row, result, ct);
    }

    internal async Task<Result> BindAsync(Guid owner, Guid conversationId, Guid requestId, CancellationToken ct)
    {
        var row = await audio.FindAsync(requestId, true, ct);
        if (row is null || row.OwnerUserId != owner || row.ConversationId is { } bound && bound != conversationId)
            return AssistantAudioErrors.NotFound;
        if (row.State != AssistantAudioState.Ready) return AssistantAudioErrors.NotReady;
        row.Bind(conversationId);
        return Result.Success();
    }

    /// <summary>Suelta los archivos de una vez y devuelve los cobros pendientes para quien termina la membresía o la cuenta.</summary>
    internal async Task<IReadOnlyList<Guid>> RemoveOwnedAsync(Guid owner, Guid? conversationId, CancellationToken ct)
    {
        var removed = await audio.RemoveOwnedAsync(owner, conversationId, ct);
        if (removed.Count == 0) return [];
        await stored.ReleaseAsync(removed.Select(row => row.FileId).ToArray(), ct);
        return removed.Where(row => row.PendingOperationId.HasValue).Select(row => row.PendingOperationId!.Value).Order().ToArray();
    }

    internal async Task RemoveAsync(AssistantAudio audioRow, CancellationToken ct)
    {
        if (audioRow.State == AssistantAudioState.Pending)
            await CompletePendingAsync(Binding(audioRow), audioRow.Id, ct);
        audio.Remove(audioRow);
        await stored.ReleaseAsync([audioRow.FileId], ct);
    }

    internal async Task CompletePendingAsync(AssistantFinancialBinding binding, Guid operationId, CancellationToken ct)
    {
        var complete = await usage.CompleteAsync(binding, operationId, ct);
        if (complete.IsFailure) throw Invariant.Broken("An admitted audio could not be closed.");
    }

    private async Task<Result> FinishLockedAsync(AssistantAudio row, AssistantChannelProviderResponse result, CancellationToken ct)
    {
        if (result.Usage is { } counts)
        {
            var recorded = await usage.RecordUsageAsync(Binding(row), row.Id, 1, counts, ct);
            if (recorded.IsFailure) return recorded;
        }
        var finalized = await usage.CompleteAsync(Binding(row), row.Id, ct);
        if (finalized.IsFailure) return finalized;
        row.Finish(result.FailureCode is null && result.Text is { Length: <= TextLimits.LegalDocument } ? result.Text : null);
        return Result.Success();
    }

    private static AssistantFinancialBinding Binding(AssistantAudio row) => new(row.OwnerUserId, Access.Business, row.TenantId);
}
