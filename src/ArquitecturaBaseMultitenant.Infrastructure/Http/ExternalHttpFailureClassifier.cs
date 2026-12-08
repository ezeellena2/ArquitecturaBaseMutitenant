using Polly;
using Polly.Timeout;

namespace ArquitecturaBaseMultitenant.Infrastructure.Http;

internal enum ExternalHttpFailureKind
{
    ConnectFailure,
    TransportFailure,
    Timeout,
    ResilienceRejected,
}

/// <summary>
/// Clasificación uniforme de fallas de transporte, vencimientos de socket y rechazos de Polly en clientes HTTP salientes
/// (<c>ADR 0077 §4</c>, <c>KAN-458</c>). No captura la cancelación pedida por quien llama cuando su token ya fue cancelado.
/// </summary>
internal static class ExternalHttpFailureClassifier
{
    public static bool TryClassify(
        Exception exception,
        CancellationToken callerCancellationToken,
        out ExternalHttpFailureKind failure)
    {
        ArgumentNullException.ThrowIfNull(exception);

        if (exception is OperationCanceledException && callerCancellationToken.IsCancellationRequested)
        {
            failure = default;
            return false;
        }

        switch (exception)
        {
            case HttpRequestException
            {
                HttpRequestError: HttpRequestError.NameResolutionError
                    or HttpRequestError.ConnectionError
                    or HttpRequestError.SecureConnectionError,
            }:
                failure = ExternalHttpFailureKind.ConnectFailure;
                return true;

            case HttpRequestException or IOException:
                failure = ExternalHttpFailureKind.TransportFailure;
                return true;

            case OperationCanceledException or TimeoutRejectedException:
                failure = ExternalHttpFailureKind.Timeout;
                return true;

            case ExecutionRejectedException:
                failure = ExternalHttpFailureKind.ResilienceRejected;
                return true;

            default:
                failure = default;
                return false;
        }
    }
}
