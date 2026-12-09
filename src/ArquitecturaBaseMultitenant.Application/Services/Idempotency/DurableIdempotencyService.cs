using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Configuration.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Services.Idempotency;

/// <summary>
/// Motor común de idempotencia <c>DurableReference</c> del núcleo (ADR 0077 §3, KAN-457): busca el vínculo confirmado por
/// <c>(OwnerUserId, Key)</c>, compara <c>Route</c> y <c>BodyHash</c> (<c>422 Request.IdempotencyKeyReused</c> si cambió el pedido) y
/// delega en el <see cref="IDurableIdempotencyContributor"/> registrado para ese <c>Kind</c> la revalidación de permisos/pertenencia
/// y la proyección de la respuesta.
/// </summary>
internal sealed class DurableIdempotencyService : IDurableIdempotencyService
{
    private readonly ICurrentUser currentUser;
    private readonly IDurableIdempotencyReader reader;
    private readonly IDurableIdempotencyRepository repository;
    private readonly IOptions<IdempotencyOptions> options;
    private readonly IUnitOfWork unitOfWork;
    private readonly TimeProvider clock;
    private readonly ILogger<DurableIdempotencyService> logger;
    private readonly Dictionary<string, IDurableIdempotencyContributor> contributorsByKind = new(StringComparer.Ordinal);

    public DurableIdempotencyService(
        ICurrentUser currentUser,
        IDurableIdempotencyReader reader,
        IDurableIdempotencyRepository repository,
        IEnumerable<IDurableIdempotencyContributor> contributors,
        IOptions<IdempotencyOptions> options,
        IUnitOfWork unitOfWork,
        TimeProvider clock,
        ILogger<DurableIdempotencyService> logger)
    {
        this.currentUser = currentUser;
        this.reader = reader;
        this.repository = repository;
        this.options = options;
        this.unitOfWork = unitOfWork;
        this.clock = clock;
        this.logger = logger;

        foreach (var contributor in contributors)
        {
            if (string.IsNullOrWhiteSpace(contributor.Kind))
            {
                throw new InvalidOperationException("Durable idempotency contributor kind cannot be empty.");
            }

            if (!contributorsByKind.TryAdd(contributor.Kind, contributor))
            {
                throw new InvalidOperationException($"Durable idempotency contributor kind '{contributor.Kind}' is declared more than once.");
            }
        }
    }

    public Task<Result<IdempotentReference?>> ValidateAsync(IdempotentRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunQuietAsync<IdempotentReference?>(logger, clock, "ValidateDurableIdempotency", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if ((currentUser.IntegrationCredentialId ?? currentUser.UserId) is not { } ownerId || ownerId == Guid.Empty)
            {
                return AccessErrors.Wrong;
            }

            var row = await reader.FindByKeyAsync(ownerId, request.Key, cancellationToken);
            if (row is null)
            {
                return Result.Success<IdempotentReference?>(null);
            }

            if (!string.Equals(row.BodyHash, request.BodyHash, StringComparison.Ordinal)
                || !string.Equals(row.Route, request.Route, StringComparison.Ordinal))
            {
                return RequestErrors.IdempotencyKeyReused;
            }

            return new IdempotentReference(row.Kind, row.TargetId, 200, null);
        });

    public Task<Result<IdempotentReplayResponse>> ReplayAsync(string kind, Guid targetId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<IdempotentReplayResponse>(logger, clock, "ReplayDurableIdempotency", async () =>
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(kind);
            if (targetId == Guid.Empty)
            {
                throw new ArgumentException("A target resource ID is required.", nameof(targetId));
            }

            if (!contributorsByKind.TryGetValue(kind, out var contributor))
            {
                throw new InvalidOperationException($"Durable idempotency contributor '{kind}' is not registered.");
            }

            return await contributor.ReplayAsync(targetId, cancellationToken);
        });

    public Task<Result<IReadOnlyList<Guid>>> ListTenantsWithExpiredAsync(CancellationToken cancellationToken) =>
        OperationLog.RunQuietAsync<IReadOnlyList<Guid>>(logger, clock, "DiscoverExpiredDurableIdempotency", async () =>
        {
            var expiredBeforeUtc = clock.GetUtcNow().UtcDateTime.AddDays(-options.Value.DurableRetentionDays);
            return Result.Success(await reader.ListTenantIdsWithExpiredAsync(expiredBeforeUtc, cancellationToken));
        });

    public Task<Result<int>> PurgeExpiredBatchAsync(int batchSize, CancellationToken cancellationToken) =>
        OperationLog.RunQuietAsync<int>(logger, clock, "PurgeExpiredDurableIdempotency", () =>
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
            var expiredBeforeUtc = clock.GetUtcNow().UtcDateTime.AddDays(-options.Value.DurableRetentionDays);
            return unitOfWork.ExecuteInTransactionAsync<Result<int>>(
                async ct => await repository.DeleteExpiredAsync(expiredBeforeUtc, batchSize, ct),
                CommitPolicy.OnSuccess,
                cancellationToken);
        });
}
