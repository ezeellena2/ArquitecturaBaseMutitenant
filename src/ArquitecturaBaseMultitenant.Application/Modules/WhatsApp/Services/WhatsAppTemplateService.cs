using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;
using WhatsAppUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Las plantillas de la organización del claim (ADR 0038): se mandan a Meta en la cuenta de cada número vigente y Meta las
/// aprueba; una aprobada no se edita, se duplica desde el front. Borrar la quita también de Meta, y deja el aviso para mirar las difusiones
/// que todavía la usan (trabajo 12).
/// </summary>
internal sealed class WhatsAppTemplateService(IWhatsAppTemplateReader reader, IWhatsAppTemplateRepository templates, WhatsAppTemplateIssuer issuer,
    WhatsAppTemplateOperationWriter operations, IWhatsAppChannelReader channels, WhatsAppTemplateRefreshRequester refresh,
    WhatsAppBroadcastTriggerIssuer broadcasts, IUnitOfWork unitOfWork, IRequestValidator validator, TimeProvider clock,
    ILogger<WhatsAppTemplateService> logger) : IWhatsAppTemplateService
{
    public Task<Result<WhatsAppTemplateListResponse>> ListAsync(WhatsAppTemplateListRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppTemplateListResponse>(logger, clock, "WhatsAppTemplateList", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var requested = await unitOfWork.ExecuteInTransactionAsync(ct => refresh.RequestAsync(false, ct),
                CommitPolicy.OnSuccess, cancellationToken);
            if (requested.IsFailure) return requested.Error;
            var page = await reader.ListAsync(false, request, cancellationToken);
            return new WhatsAppTemplateListResponse(page.Map(WhatsAppTemplateResponseBuilder.Response),
                await reader.CountAsync(false, WhatsAppTemplateStatus.Approved, cancellationToken), null, null);
        });

    public Task<Result<WhatsAppTemplateResponse>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppTemplateResponse>(logger, clock, "WhatsAppTemplateGet", async () => await FindAsync(id, cancellationToken));

    public Task<Result<WhatsAppTemplateResponse>> CreateAsync(CreateWhatsAppTemplateRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppTemplateResponse>(logger, clock, "WhatsAppTemplateCreate", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var template = WhatsAppTemplate.Create(request.Name!, request.Language!, request.Category!.Value, request.Body!,
                request.Variables?.Select(variable => new WhatsAppTemplateVariable(variable.Label!.Trim(), variable.Example!.Trim())) ?? [],
                request.HeaderFormat);
            if (operations.Reserved(template.MetaName) || await reader.NameTakenAsync(false, template.MetaName, cancellationToken)) return WhatsAppErrors.TemplateNameTaken;
            if ((await channels.ListTemplateAccountsAsync(false, cancellationToken)).Count == 0) return WhatsAppErrors.TemplateNumberRequired;
            List<(WhatsAppTemplateAccountRow Account, Guid Id)> requests = [];
            try
            {
                var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    requests = await operations.PrepareAsync(template, false, ct);
                    if (requests.Count == 0) return Result.Success();
                    templates.Add(template);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, cancellationToken);
                if (saved.IsFailure) return saved.Error;
            }
            catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == WhatsAppUniqueKeys.TemplateName)
            { return WhatsAppErrors.TemplateNameTaken; }
            if (requests.Count == 0) return WhatsAppErrors.TemplateNameTaken;
            var submitted = await issuer.SubmitAsync(requests, cancellationToken);
            if (submitted.IsFailure) return submitted.Error;
            return await FindAsync(template.Id, cancellationToken);
        });

    public Task<Result> DeleteAsync(Guid id, DeleteWhatsAppTemplateRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "WhatsAppTemplateDelete", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return Result.Failure(invalid);
            var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var removed = await operations.RemoveAsync(id, request.Version, templates.GetAsync, templates.Remove, ct);
                if (removed.IsSuccess) await broadcasts.RecheckAsync(ct);
                return removed;
            }, CommitPolicy.OnSuccess, cancellationToken);
            if (saved.IsFailure) return Result.Failure(saved.Error);
            await issuer.SubmitAsync(saved.Value, cancellationToken);
            return Result.Success();
        });

    private async Task<Result<WhatsAppTemplateResponse>> FindAsync(Guid id, CancellationToken ct) =>
        await reader.FindAsync(false, id, ct) is { } row ? WhatsAppTemplateResponseBuilder.Response(row) : WhatsAppErrors.TemplateNotFound;
}
