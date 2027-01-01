using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Una señal local por llamada admitida, sin mensajes, sondeo ni cambios de lectura en la bandeja.</summary>
internal sealed class WhatsAppTypingWriter(WhatsAppAssistantTurnPolicy policy, IWhatsAppChatRepository chats,
    IWhatsAppTypingSignal signal, IWhatsAppAssistantTurnReader turns, TimeProvider clock, ILogger<WhatsAppTypingWriter> logger) : IConversationPreparation
{
    public async Task<IDisposable?> BeginAsync(Guid tenantId, Guid channelId, Guid chatId, Guid messageId, DateTime dueAtUtc,
        Task pending, CancellationToken ct)
    {
        try
        {
            if (pending.IsCompleted || ct.IsCancellationRequested || policy.OrganizationInScope() != tenantId
                || !await policy.CanRunAsync(ct)) return null;
            var wamid = await turns.FindLatestInboundWamidAsync(chatId, messageId, ct);
            if (string.IsNullOrWhiteSpace(wamid)) return null;
            var chat = await chats.FindForAssistantTurnAsync(chatId, ct);
            var turn = new RunWhatsAppAssistantTurn(tenantId, chatId, messageId, dueAtUtc);
            if (chat is null || chat.IsTaken || chat.TenantId != tenantId || chat.ChannelId != channelId
                || !WhatsAppAssistantTurnPolicy.IsCurrent(chat, turn) || !chat.IsWindowOpen(clock.GetUtcNow().UtcDateTime)
                || pending.IsCompleted || ct.IsCancellationRequested) return null;

            var target = new WhatsAppTypingTarget(tenantId, channelId, chatId, messageId, wamid);
            return Observe(target, chat, pending, ct);
        }
        catch (Exception error)
        {
            // La señal nunca sustituye el resultado ni interrumpe la liquidación de la llamada ya iniciada.
            ExceptionLog.Write(logger, nameof(WhatsAppTypingWriter), error);
            return null;
        }
    }

    private Observation? Observe(WhatsAppTypingTarget target, WhatsAppChat chat, Task pending, CancellationToken ct)
    {
        var permit = signal.Authorize(target);
        if (permit is null || permit.Target != target || !permit.Withdrawn.CanBeCanceled
            || permit.Withdrawn.IsCancellationRequested || ct.IsCancellationRequested || pending.IsCompleted
            || !chat.IsWindowOpen(clock.GetUtcNow().UtcDateTime)) return null;
        return new Observation(signal.Start(permit), logger, permit.Withdrawn, ct);
    }

    /// <summary>Detiene la observación local una sola vez, incluso si se revoca durante el alta.</summary>
    private sealed class Observation : IDisposable
    {
        private readonly CancellationTokenRegistration _withdrawal;
        private readonly CancellationTokenRegistration _cancellation;
        private readonly ILogger _logger;
        private IDisposable? _active;

        internal Observation(IDisposable active, ILogger logger, CancellationToken withdrawn, CancellationToken ct)
        {
            _logger = logger;
            _active = active;
            _withdrawal = withdrawn.Register(Stop);
            _cancellation = ct.Register(Stop);
        }

        private void Stop()
        {
            try { Interlocked.Exchange(ref _active, null)?.Dispose(); }
            catch (Exception error) { ExceptionLog.Write(_logger, nameof(WhatsAppTypingWriter), error); }
        }

        public void Dispose()
        {
            Stop();
            _withdrawal.Dispose();
            _cancellation.Dispose();
        }
    }
}
