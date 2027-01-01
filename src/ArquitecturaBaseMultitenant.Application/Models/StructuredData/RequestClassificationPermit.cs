using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>
/// Permiso efímero del servidor para una única salida. La referencia abierta y el intento
/// viajan juntos al transporte, fuera del contenido enviado al modelo y sin material de la clave.
/// </summary>
public sealed class RequestClassificationPermit
{
    private Func<CancellationToken, Task<bool>>? check;

    internal RequestClassificationPermit(Func<CancellationToken, Task<bool>> revalidate) => check = revalidate;

    internal RequestClassificationPermit(OpenRouterUsageAttempt attempt, OpenRouterUsageConnection opened,
        Func<CancellationToken, Task<bool>> revalidate) : this(revalidate) =>
        (Attempt, Opened) = (attempt, opened);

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
        return true;
    }

    public override string ToString() => nameof(RequestClassificationPermit);
}
