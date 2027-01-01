using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Dentro del ámbito vinculado, el comprobante pertenece a la cuenta, el período y el contenido confirmado.</summary>
internal sealed class HelpdeskChatOrderRequester(HelpdeskAccessGuard access, IExecutionActorContext actors,
    ILoginMethodRepository methods, IDurableIdempotencyService receipts, IIdempotentRequestScope attempts,
    IHelpdeskChatChannel channel, IHelpdeskChatOrderService orders, IHelpdeskChatRepository drafts, TimeProvider clock)
{
    internal async Task<Result<bool>> SubmitAsync(HelpdeskChatSubmission order, CancellationToken ct)
    {
        var key = Request(order);
        if (!await AllowedAsync(order, ct)) return false;
        var existing = await ReadReceiptAsync(order, key, ct);
        if (existing.IsFailure) return existing.Error;
        if (existing.Value is not null) return await AllowedAsync(order, ct);

        var captures = new List<HelpdeskCapture>();
        foreach (var photo in order.Photos)
        {
            if (!await AllowedAsync(order, ct)) return false;
            var file = await channel.FindPhotoAsync(order.ChannelId, order.ChatId, order.DraftId, photo.MediaId, ct);
            ct.ThrowIfCancellationRequested();
            if (file is null || !Matches(order, photo, file)) return false;
            captures.Add(file.Capture with { ExpectedSha256 = file.Sha256 });
        }
        if (!await AllowedAsync(order, ct)) return false;

        using var attempt = attempts.Enter(key);
        var result = await orders.CreateFromChatAsync(order, captures, RecoverAsync, ct);
        ct.ThrowIfCancellationRequested();
        return result.IsSuccess && await AllowedAsync(order, ct);

        async Task<Result<IdempotentReplayResponse<HelpdeskCreatedResponse>?>> RecoverAsync(CancellationToken token)
        {
            // El repositorio de métodos solo admite lecturas dentro de la transacción de la cuenta.
            var phone = await methods.GetIdentityHintAsync(order.UserId, order.MethodId, token);
            if (phone?.Type != LoginMethodType.Phone || phone.Id != order.MethodId || phone.VerifiedAtUtc != order.VerifiedAtUtc)
                return HelpdeskAccessGuard.Forbidden;
            var previous = await ReadReceiptAsync(order, key, token);
            if (previous.IsFailure || previous.Value is not null) return previous;
            if (!await drafts.CompleteAsync(order.ChatId, order.MessageId, order.DraftId, order.UserId, token))
                return HelpdeskAccessGuard.Forbidden;
            return previous;
        }
    }

    private async Task<Result<IdempotentReplayResponse<HelpdeskCreatedResponse>?>> ReadReceiptAsync(
        HelpdeskChatSubmission order, IdempotentRequest key, CancellationToken ct)
    {
        var found = await receipts.ValidateAsync(key, ct);
        if (found.IsFailure) return found.Error;
        if (!await AllowedAsync(order, ct)) return HelpdeskAccessGuard.Forbidden;
        if (found.Value is not { } receipt)
            return Result.Success<IdempotentReplayResponse<HelpdeskCreatedResponse>?>(null);
        if (receipt.Kind != HelpdeskRequestIdempotencyContributor.ReferenceKind) return HelpdeskAccessGuard.Forbidden;
        var replay = await receipts.ReplayAsync(receipt.Kind, receipt.Id, ct);
        if (replay.IsFailure) return replay.Error;
        if (replay.Value is not IdempotentReplayResponse<HelpdeskCreatedResponse> saved
            || saved.Reference.Id != receipt.Id || saved.Reference.Kind != receipt.Kind) return HelpdeskAccessGuard.Forbidden;
        return Result.Success<IdempotentReplayResponse<HelpdeskCreatedResponse>?>(saved);
    }

    private async Task<bool> AllowedAsync(HelpdeskChatSubmission order, CancellationToken ct)
    {
        if (!AuthorizedActor(order)) return false;
        var route = await channel.ReadAsync(order.ChannelId, order.ChatId, ct);
        var current = route?.PlatformAccountFor(order.ChannelId, order.ChatId);
        if (current is null || current.UserId != order.UserId || current.MethodId != order.MethodId
            || current.VerifiedAtUtc != order.VerifiedAtUtc || !current.Organizations.Contains(order.Organization)
            || order.Photos.Count > HelpdeskChatPolicy.Limit(current)) return false;
        var member = await access.CheckRequesterAsync(ct);
        ct.ThrowIfCancellationRequested();
        return member.IsSuccess && member.Value.UserId == order.UserId && member.Value.TenantId == order.Organization.TenantId
            && member.Value.PeriodId == order.Organization.PeriodId && AuthorizedActor(order);
    }

    private bool AuthorizedActor(HelpdeskChatSubmission order) =>
        channel.IsAvailable && order.ExpiresAtUtc > clock.GetUtcNow().UtcDateTime
        && actors.Actor is { Channel: CapabilityChannel.WhatsApp, Access: Access.Business, TenantKind: TenantKind.Business } actor
        && actor.OwnerUserId == order.UserId && actor.TenantId == order.Organization.TenantId;

    private static bool Matches(HelpdeskChatSubmission order, HelpdeskChatPhoto photo, HelpdeskChatAttachment file) =>
        file.ChannelId == order.ChannelId && file.ChatId == order.ChatId && file.DraftId == order.DraftId
        && file.MediaId == photo.MediaId && HelpdeskCapture.Types.Contains(photo.MimeType, StringComparer.OrdinalIgnoreCase)
        && string.Equals(file.Capture.MediaType, photo.MimeType, StringComparison.OrdinalIgnoreCase)
        && FileSha256.Decode(file.Sha256) is { } digest
        && (photo.Sha256 is null || FileSha256.Decode(photo.Sha256) is { } expected && expected.SequenceEqual(digest));

    private static IdempotentRequest Request(HelpdeskChatSubmission order)
    {
        // El título se traduce en cada entrega. El tipo y el resto de la decisión son independientes del idioma.
        var body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            order.ChannelId,
            order.ChatId,
            order.MessageId,
            order.UserId,
            order.MethodId,
            order.VerifiedAtUtc,
            order.Organization.TenantId,
            order.Organization.PeriodId,
            order.Request.Type,
            order.Request.Description,
            order.Request.Visibility,
            order.Photos,
        });
        return new(order.DraftId, Convert.ToHexStringLower(SHA256.HashData(body)), "helpdesk:platform-whatsapp:v1");
    }
}
