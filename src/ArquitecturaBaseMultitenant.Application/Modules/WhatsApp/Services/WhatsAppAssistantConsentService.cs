using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Una transacción por decisión de la aplicación, sin enviar mensajes ni crear espacios personales.</summary>
internal sealed class WhatsAppAssistantConsentService(IUnitOfWork unitOfWork, WhatsAppAssistantConsentWriter writer,
    IRequestValidator validator, TimeProvider clock, ILogger<WhatsAppAssistantConsentService> logger) : IWhatsAppAssistantConsentService
{
    public Task<Result> UpdatePhoneAsync(UpdateWhatsAppAssistantPhoneRequest request, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "UpdateWhatsAppAssistantPhone", async () =>
            await validator.ValidateAsync(request, ct) is { } invalid ? Result.Failure(invalid)
                : await SetPhoneAsync(request.PhoneId!.Value, request.Allowed!.Value, request.NoticeVersion, ct));

    public Task<Result> UpdateLinkAsync(Guid linkId, UpdateWhatsAppAssistantLinkRequest request, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "UpdateWhatsAppAssistantLink", async () =>
            await validator.ValidateAsync(request, ct) is { } invalid ? Result.Failure(invalid)
                : await SetLinkAsync(linkId, request.Allowed!.Value, request.NoticeVersion, ct));

    public Task<Result> SetPhoneAsync(Guid phoneId, bool allowed, string? noticeVersion, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "WhatsAppAssistantPhoneConsent", () =>
            phoneId == Guid.Empty ? Task.FromResult(Result.Failure(WhatsAppErrors.LinkNotFound))
                : unitOfWork.ExecuteInTransactionAsync(token => writer.SetPhoneAsync(phoneId, allowed, noticeVersion, token),
                    CommitPolicy.OnSuccess, ct));

    public Task<Result> SetLinkAsync(Guid linkId, bool allowed, string? noticeVersion, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "WhatsAppAssistantLinkConsent", () =>
            linkId == Guid.Empty ? Task.FromResult(Result.Failure(WhatsAppErrors.LinkNotFound))
                : unitOfWork.ExecuteInTransactionAsync(token => writer.SetLinkAsync(linkId, allowed, noticeVersion, token),
                    CommitPolicy.OnSuccess, ct));

    public Task<Result> RevokeMemberAsync(Guid memberId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "WhatsAppAssistantMemberRevocation", () =>
            memberId == Guid.Empty ? Task.FromResult(Result.Failure(MemberErrors.NotFound))
                : unitOfWork.ExecuteInTransactionAsync(token => writer.RevokeMemberAsync(memberId, token), CommitPolicy.OnSuccess, ct));
}
