using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Companies;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Números de la organización del claim: alta embebida, medio de pago, a quién atienden y desconexión (D7). Conectar, revisar o desconectar
/// uno cambia por dónde salen las difusiones, así que deja el aviso para mirarlas (trabajo 12).
/// </summary>
internal sealed class WhatsAppNumberService(IWhatsAppChannelReader reader, IWhatsAppChannelRepository channels,
    WhatsAppChannelCreator creator, ICompanyReader companies,
    IWhatsAppChannelSettings settings, WhatsAppTemplateRefreshRequester refresh, IUnitOfWork unitOfWork, IRequestValidator validator, TimeProvider clock,
    WhatsAppTemplateOperationWriter templateOperations, WhatsAppBroadcastTriggerIssuer broadcasts,
    ILogger<WhatsAppNumberService> logger) : IWhatsAppNumberService
{
    public Task<Result<WhatsAppNumberListResponse>> ListAsync(WhatsAppNumberListRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppNumberListResponse>(logger, clock, "WhatsAppNumberList", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var numbers = await reader.ListOrganizationAsync(request, nowUtc, cancellationToken);
            var pending = await reader.ListOrganizationPendingAsync(nowUtc, cancellationToken);
            return new WhatsAppNumberListResponse(numbers,
                pending.Count(item => item.Status == WhatsAppNumberStatus.PaymentMissing),
                settings.Signup,
                pending.Count(item => item.Status == WhatsAppNumberStatus.ReconnectRequired),
                pending.Count(item => item.Status == WhatsAppNumberStatus.Restricted));
        });

    public Task<Result<WhatsAppNumberResponse>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppNumberResponse>(logger, clock, "WhatsAppNumberGet", async () =>
            await reader.FindOrganizationAsync(id, clock.GetUtcNow().UtcDateTime, cancellationToken) is { } number
                ? number : WhatsAppErrors.NumberNotFound);

    public Task<Result<PagedResult<WhatsAppReferenceResponse>>> ListCompanyOptionsAsync(WhatsAppCompanyOptionListRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<WhatsAppReferenceResponse>>(logger, clock, "WhatsAppNumberCompanyOptions", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var page = await companies.ListAsync(new ListCompaniesRequest
            {
                Page = request.Page,
                PageSize = request.PageSize,
                Search = request.Search,
                Status = CompanyStatus.Active,
            }, cancellationToken);
            return page.Map(company => new WhatsAppReferenceResponse(company.Id, company.Name));
        });

    public Task<Result<WhatsAppNumberConnectResult>> ConnectAsync(ConnectWhatsAppNumberRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppNumberConnectResult>(logger, clock, "WhatsAppNumberConnect", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (request.CompanyId is { } companyId && !await IsActiveCompanyAsync(companyId, cancellationToken)) return CompanyErrors.NotFound;
            var step = await creator.ExecuteOrganizationSignupAsync(request, cancellationToken);
            if (step.IsFailure) return step.Error;
            if (step.Value.Selection is { } selection)
                return new WhatsAppNumberConnectResult(null, selection);
            Result<WhatsAppConnectedChannel> saved;
            try
            {
                saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    var connected = await creator.ConnectOrganizationAsync(request.CompanyId, step.Value.Input, step.Value.Connected!, ct,
                        step.Value.FromSelection);
                    if (connected.IsSuccess)
                    {
                        await templateOperations.ReconnectAsync(connected.Value.Channel, ct);
                        await broadcasts.RecheckAsync(ct);
                    }
                    return await refresh.ConnectedAsync(connected, platform: false, ct);
                }, CommitPolicy.OnSuccess, cancellationToken);
            }
            catch (UniqueConstraintViolationException exception) when (WhatsAppChannelCreator.ConflictFor(exception) is { } conflict)
            { return conflict; }
            if (saved.IsFailure) return saved.Error;
            await creator.EnsureSubscribedAsync(saved.Value, cancellationToken);
            await creator.TryUnsubscribeAsync(saved.Value.Unsubscribe, cancellationToken);
            var loaded = await FindAsync(saved.Value.Channel.Id, cancellationToken);
            return loaded.IsSuccess ? new WhatsAppNumberConnectResult(loaded.Value) : loaded.Error;
        });

    public Task<Result<WhatsAppNumberResponse>> CheckAsync(Guid id, CheckWhatsAppNumberRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppNumberResponse>(logger, clock, "WhatsAppNumberCheck", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (await reader.FindOrganizationAsync(id, clock.GetUtcNow().UtcDateTime, cancellationToken) is null
                || await reader.FindSendingAsync(id, string.Empty, cancellationToken) is not { } sending) return WhatsAppErrors.NumberNotFound;
            var outcome = await creator.ProbeCheckAsync(sending.Id, sending.WabaId, sending.PhoneNumberId, sending.EncryptedToken, cancellationToken);
            if (outcome.IsFailure) return outcome.Error;
            var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                // El mismo lock que el webhook y el rechazo del outbox: si no, uno de los dos choca por versión.
                await channels.LockNumberAsync(sending.PhoneNumberId, ct);
                var channel = await channels.GetOrganizationAsync(id, request.Version, ct);
                if (channel is null) return Result.Failure(WhatsAppErrors.NumberNotFound);
                if (creator.ApplyCheck(channel, outcome.Value)) await broadcasts.RecheckAsync(ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
            return saved.IsFailure ? saved.Error : await FindAsync(id, cancellationToken);
        });

    public Task<Result<WhatsAppNumberResponse>> UpdateAsync(Guid id, UpdateWhatsAppNumberRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppNumberResponse>(logger, clock, "WhatsAppNumberUpdate", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (request.CompanyId is { } companyId && !await IsActiveCompanyAsync(companyId, cancellationToken)) return CompanyErrors.NotFound;
            if (await reader.FindSendingAsync(id, string.Empty, cancellationToken) is not { } target) return WhatsAppErrors.NumberNotFound;
            var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                // El mismo lock que el webhook y el rechazo del outbox: si no, uno de los dos choca por versión.
                await channels.LockNumberAsync(target.PhoneNumberId, ct);
                var channel = await channels.GetOrganizationAsync(id, request.Version, ct);
                if (channel is null) return Result.Failure(WhatsAppErrors.NumberNotFound);
                creator.ServeCompany(channel, request.CompanyId);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
            return saved.IsFailure ? saved.Error : await FindAsync(id, cancellationToken);
        });

    public Task<Result> DisconnectAsync(Guid id, DeleteWhatsAppNumberRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "WhatsAppNumberDisconnect", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (await reader.FindOrganizationAsync(id, clock.GetUtcNow().UtcDateTime, cancellationToken) is null
                || await reader.FindSendingAsync(id, string.Empty, cancellationToken) is not { } target)
                return WhatsAppErrors.NumberNotFound;
            var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await channels.LockNumberAsync(target.PhoneNumberId, ct);
                var channel = await channels.GetOrganizationAsync(id, request.Version, ct);
                if (channel is null) return Result.Failure<WhatsAppWabaAccess?>(WhatsAppErrors.NumberNotFound);
                await templateOperations.DisconnectAsync(channel, ct);
                await broadcasts.RecheckAsync(ct);
                return Result.Success(creator.Disconnect(channel, "WhatsApp number disconnected"));
            }, CommitPolicy.OnSuccess, cancellationToken);
            if (saved.IsFailure) return saved.Error;
            await creator.TryUnsubscribeAsync(saved.Value, cancellationToken);
            return Result.Success();
        });

    private async Task<Result<WhatsAppNumberResponse>> FindAsync(Guid id, CancellationToken ct) =>
        await reader.FindOrganizationAsync(id, clock.GetUtcNow().UtcDateTime, ct) is { } number ? number : WhatsAppErrors.NumberNotFound;

    private async Task<bool> IsActiveCompanyAsync(Guid companyId, CancellationToken ct) =>
        await companies.FindByIdAsync(companyId, ct) is { Status: CompanyStatus.Active };
}
