using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>
/// Permiso efímero del servidor para una única salida. La referencia abierta y el intento
/// viajan juntos al transporte, fuera del contenido enviado al modelo y sin material de la clave.
/// </summary>
public sealed class RequestClassificationPermit
{
    private Func<CancellationToken, Task<bool>>? check;
    private Func<CancellationToken, Task<bool>>? dispatch;
    private Func<CancellationToken, Task>? release;

    internal RequestClassificationPermit(Func<CancellationToken, Task<bool>> revalidate) => check = revalidate;

    internal RequestClassificationPermit(OpenRouterUsageAttempt attempt, OpenRouterUsageConnection opened,
        Func<CancellationToken, Task<bool>> revalidate, Func<CancellationToken, Task>? returnReservation = null) : this(revalidate) =>
        (Attempt, Opened, release) = (attempt, opened, returnReservation);

    internal OpenRouterUsageAttempt? Attempt { get; }
    internal OpenRouterUsageConnection? Opened { get; }
    internal bool Started { get; private set; }

    /// <summary>El adaptador de Plataforma exige una conexión vinculada al intento, incluso si el solicitante lo autorizó.</summary>
    public bool HasPlatformConnection() =>
        Attempt is { Binding.Account: { Owner: OpenRouterOwner.Platform, OrganizationId: null } } attempt
        && Opened is { OrganizationId: null, CanInfer: true } opened
        && opened.Id == attempt.Binding.ConnectionId && opened.Version == attempt.Binding.ConnectionVersion;

    /// <summary>Una denegación, cancelación o excepción tampoco habilita un segundo envío.</summary>
    public async Task<bool> TryBeginSendAsync(CancellationToken ct)
    {
        var revalidate = Interlocked.Exchange(ref check, null);
        ct.ThrowIfCancellationRequested();
        if (revalidate is null || !await revalidate(ct)) return false;
        ct.ThrowIfCancellationRequested();
        Started = true;
        Interlocked.Exchange(ref dispatch, revalidate);
        return true;
    }

    /// <summary>El transporte prepara la petición para la versión original. La última relectura usa la misma toma,
    /// incluso si dos transportes compiten o la conexión cambia mientras se prepara el envío.</summary>
    public async Task<bool> TryAuthorizeTransportAsync(string model, Func<uint, CancellationToken, Task<bool>> prepare,
        CancellationToken ct)
    {
        var revalidate = Interlocked.Exchange(ref dispatch, null);
        ct.ThrowIfCancellationRequested();
        if (revalidate is null || !HasPlatformConnection() || Attempt is not { } attempt
            || Opened is not { Version: > 0 } connection) return false;

        var binding = attempt.Binding;
        if (binding.Actor.Access != Access.Platform || binding.Request.Model != model || string.IsNullOrWhiteSpace(model)
            || binding.Request.Classification is not { } grant || grant.RequestId != attempt.OperationId
            || grant.AuthorizationId != attempt.AttemptId
            || !OpenRouterUsagePolicy.ValidClassification(binding.Request, binding.Account, connection.Id))
            return false;

        if (!await prepare(connection.Version, ct) || !await revalidate(ct)) return false;
        ct.ThrowIfCancellationRequested();
        return true;
    }

    /// <summary>Solo si el proveedor rechazó el pedido sin generar: devuelve la reserva una vez. No habilita otro envío.</summary>
    public Task ReleaseRefusedAsync(CancellationToken ct) =>
        Started && Interlocked.Exchange(ref release, null) is { } give ? give(ct) : Task.CompletedTask;

    public override string ToString() => nameof(RequestClassificationPermit);
}
