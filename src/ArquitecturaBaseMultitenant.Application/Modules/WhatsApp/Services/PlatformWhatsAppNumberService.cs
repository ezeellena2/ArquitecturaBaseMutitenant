using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// El número de Plataforma (decisión 3): conectarlo desde la pantalla reemplaza al anterior; sin número conectado,
/// códigos y avisos salen por correo. Después de cada cambio se relee el estado que usan ingreso y avisos.
/// </summary>
internal sealed class PlatformWhatsAppNumberService(IWhatsAppChannelReader reader, IWhatsAppChannelRepository channels,
    WhatsAppChannelCreator creator, WhatsAppChannelAuditWriter audit,
    IWhatsAppChannelSettings settings, IWhatsAppChannelCache cache, WhatsAppTemplateRefreshRequester refresh, IUnitOfWork unitOfWork, IRequestValidator validator,
    TimeProvider clock, ILogger<PlatformWhatsAppNumberService> logger) : IPlatformWhatsAppNumberService
{
    public Task<Result<PlatformWhatsAppNumberResponse>> GetAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PlatformWhatsAppNumberResponse>(logger, clock, "PlatformWhatsAppNumberGet", async () =>
            await ResponseAsync(cancellationToken));

    public Task<Result<PlatformWhatsAppNumberConnectResult>> ConnectAsync(ConnectPlatformWhatsAppNumberRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PlatformWhatsAppNumberConnectResult>(logger, clock, "PlatformWhatsAppNumberConnect", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var step = await creator.ExecutePlatformSignupAsync(request, cancellationToken);
            if (step.IsFailure) return step.Error;
            if (step.Value.Selection is { } selection)
                return new PlatformWhatsAppNumberConnectResult(null, selection);
            Result<WhatsAppConnectedChannel> saved;
            try
            {
                saved = await unitOfWork.ExecuteInTransactionAsync(
                    async ct => await refresh.ConnectedAsync(await creator.ConnectPlatformAsync(
                        step.Value.Input, step.Value.Connected!, ct, step.Value.FromSelection), platform: true, ct),
                    CommitPolicy.OnSuccess, cancellationToken);
            }
            catch (UniqueConstraintViolationException exception) when (WhatsAppChannelCreator.ConflictFor(exception) is { } conflict)
            { return conflict; }
            if (saved.IsFailure) return saved.Error;
            await cache.RefreshAsync(cancellationToken);
            await creator.EnsureSubscribedAsync(saved.Value, cancellationToken);
            await creator.TryUnsubscribeAsync(saved.Value.Unsubscribe, cancellationToken);
            return new PlatformWhatsAppNumberConnectResult(await ResponseAsync(cancellationToken));
        });

    public Task<Result<PlatformWhatsAppNumberResponse>> CheckAsync(CheckWhatsAppNumberRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PlatformWhatsAppNumberResponse>(logger, clock, "PlatformWhatsAppNumberCheck", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (await reader.FindPlatformStateAsync(cancellationToken) is not { } state
                || await reader.FindSendingAsync(state.Id, state.PhoneNumberId, cancellationToken) is not { WabaId.Length: > 0 } sending)
                return WhatsAppErrors.NumberNotFound;
            var outcome = await creator.ProbeCheckAsync(sending.Id, sending.WabaId, sending.PhoneNumberId, sending.EncryptedToken, cancellationToken);
            if (outcome.IsFailure) return outcome.Error;
            var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                // El mismo lock que el webhook y el rechazo del outbox: si no, uno de los dos choca por versión.
                await channels.LockNumberAsync(state.PhoneNumberId, ct);
                var channel = await channels.GetPlatformAsync(request.Version, ct);
                if (channel is null || channel.Id != state.Id) return Result.Failure(WhatsAppErrors.NumberNotFound);
                creator.ApplyCheck(channel, outcome.Value);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
            if (saved.IsFailure) return saved.Error;
            await cache.RefreshAsync(cancellationToken);
            return await ResponseAsync(cancellationToken);
        });

    public Task<Result<PlatformWhatsAppNumberResponse>> UpdateAsync(UpdatePlatformWhatsAppNumberRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PlatformWhatsAppNumberResponse>(logger, clock, "PlatformWhatsAppNumberUpdate", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (await reader.FindPlatformStateAsync(cancellationToken) is not { } state) return WhatsAppErrors.NumberNotFound;
            var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                // El mismo lock que el webhook y el rechazo del outbox: si no, uno de los dos choca por versión.
                await channels.LockNumberAsync(state.PhoneNumberId, ct);
                var channel = await channels.GetPlatformAsync(request.Version, ct);
                if (channel is null) return Result.Failure(WhatsAppErrors.NumberNotFound);
                var changes = new SecurityEventChanges();
                changes.AddBoolean("whatsappConsultationsEnabled", channel.ConsultationsEnabled, request.ConsultationsEnabled);
                channel.SetConsultations(request.ConsultationsEnabled!.Value);
                channels.MarkUpdated(channel);
                audit.Record(channel, "WhatsApp platform consultations changed", changes);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
            if (saved.IsFailure) return saved.Error;
            await cache.RefreshAsync(cancellationToken);
            return await ResponseAsync(cancellationToken);
        });

    private async Task<PlatformWhatsAppNumberResponse> ResponseAsync(CancellationToken ct)
    {
        var row = await reader.FindPlatformAsync(clock.GetUtcNow().UtcDateTime, ct);
        return new PlatformWhatsAppNumberResponse(row?.Number, row?.ConsultationsEnabled ?? false, row?.SystemMessagesThisMonth ?? 0, settings.Signup);
    }
}
