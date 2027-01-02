using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>El costo sale de la cuenta del proveedor, consultado aparte. El importe de la respuesta de texto no acredita nada.</summary>
internal sealed class PlatformClassificationOfferService(IPlatformClassificationOfferRepository offers,
    IPlatformClassificationOfferReader reader, IOpenRouterConnectionRepository connections,
    IPayloadProtector protector, IOpenRouterReceiptClient receipts, IUnitOfWork work, TimeProvider clock,
    ILogger<PlatformClassificationOfferService> logger) : IPlatformClassificationOfferService
{
    public Task<Result<bool>> IssueAsync(PlatformClassificationOfferRow row, CancellationToken ct) =>
        OperationLog.RunAsync<bool>(logger, clock, "IssueClassificationOffer", () =>
            work.ExecuteInTransactionAsync<Result<bool>>(async token => await offers.TryAddAsync(row, token),
                CommitPolicy.OnSuccess, ct));

    public Task<Result> RecordGenerationAsync(RequestClassificationPermit permit, string generationId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RecordClassificationGeneration", async () =>
        {
            if (permit is not { Started: true, Attempt: { } attempt }) return AccessErrors.Wrong;
            return await work.ExecuteInTransactionAsync<Result>(async token =>
                await offers.SetGenerationAsync(attempt.OperationId, attempt.AttemptId, generationId, token)
                    ? Result.Success() : RequestErrors.ConcurrencyConflict, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<OpenRouterUsageAttempt?>> CreditAsync(Guid organizationId, Guid operationId, CancellationToken ct) =>
        OperationLog.RunAsync<OpenRouterUsageAttempt?>(logger, clock, "CreditClassification", async () =>
        {
            if (await reader.FindAsync(organizationId, operationId, ct) is not { CanReconcile: true, Tariff: { } tariff })
                return Pending;
            var attempt = new OpenRouterUsageAttempt(operationId, tariff.AttemptId, tariff.Quote.Binding);
            // Sin referencia no hubo respuesta que cobrar. La conciliación decide si la reserva venció sin toma.
            if (await offers.FindGenerationAsync(operationId, tariff.AttemptId, ct) is not { } generation
                || await reader.FindReceiptAsync(operationId, tariff.AttemptId, ct) is not null)
                return Result.Success<OpenRouterUsageAttempt?>(attempt);
            if (await FindCostAsync(generation, ct) is not { } cost) return Pending;
            var amount = new Money(cost, tariff.Quote.Maximum.Currency).Round(12);
            var evidence = new OpenRouterReceiptReading(tariff.Quote, new(attempt, generation, amount), true, true);
            return await work.ExecuteInTransactionAsync<Result<OpenRouterUsageAttempt?>>(async token =>
            {
                await offers.ConfirmAsync(evidence, token);
                return Result.Success<OpenRouterUsageAttempt?>(attempt);
            }, CommitPolicy.OnSuccess, ct);
        });

    private static Result<OpenRouterUsageAttempt?> Pending => Result.Success<OpenRouterUsageAttempt?>(null);

    private async Task<decimal?> FindCostAsync(string generation, CancellationToken ct)
    {
        var (_, connection) = await connections.ReadAsync(ct);
        return connection is not null
            && protector.TryUnprotect(connection.ProtectedKey, PlatformOpenRouterConnection.ProtectionScope) is { } key
            && PlatformOpenRouterConnection.IsUsableKey(key) ? await receipts.FindCostAsync(key, generation, ct) : null;
    }
}
