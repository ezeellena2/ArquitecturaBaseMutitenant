using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

/// <summary>Máximo calculado por el servidor para una llamada del turno, en el período y tarifa indicados.</summary>
public sealed record OpenRouterUsageQuote(Guid OperationId, OpenRouterUsageBinding Binding, Guid TurnId,
    Guid TariffId, Guid WindowId, Money Maximum, DateTime ExpiresAtUtc, DateOnly? DayUtc = null)
{
    public override string ToString() => nameof(OpenRouterUsageQuote);
}

/// <summary>Acumulado independiente de un día de Plataforma, leído y actualizado junto al mes.</summary>
public sealed record OpenRouterUsageDay(DateOnly DayUtc, Money Limit, Money Spent, Money Held)
{
    public DateOnly MonthUtc => new(DayUtc.Year, DayUtc.Month, 1);
    public override string ToString() => nameof(OpenRouterUsageDay);
}

/// <summary>Presupuesto del período del titular. En clasificación, es el mensual con su día obligatorio.</summary>
public sealed record OpenRouterUsageBudget(OpenRouterUsageAccount Account, Guid WindowId, Money Limit,
    Money Spent, Money Held, string? Purpose = null, DateOnly? MonthUtc = null, OpenRouterUsageDay? Daily = null)
{
    public override string ToString() => nameof(OpenRouterUsageBudget);
}

/// <summary>Importe definitivo acreditado para el intento original, incluso si no se pudo entregar la respuesta.</summary>
public sealed record OpenRouterUsageReceipt(OpenRouterUsageAttempt Attempt, string Reference, Money Amount)
{
    public override string ToString() => nameof(OpenRouterUsageReceipt);
}

/// <summary>La toma queda pendiente hasta recibir evidencia definitiva. Nunca se toma dos veces.</summary>
public sealed record OpenRouterUsageEntry(OpenRouterUsageAttempt Attempt, OpenRouterUsageQuote Quote,
    OpenRouterUsageReservation Reservation, OpenRouterUsageReceipt? Receipt = null, bool Released = false)
{
    public override string ToString() => nameof(OpenRouterUsageEntry);
}

/// <summary>Ruta exacta que acredita la tarifa local. El proveedor es un identificador permitido, nunca una URL.</summary>
public sealed record OpenRouterClassificationRoute(string Model, string Provider, int MaxTokens)
{
    public override string ToString() => nameof(OpenRouterClassificationRoute);
}

/// <summary>Tarifa aprobada para el intento, con su máximo técnico y vigencia local del catálogo.</summary>
public sealed record OpenRouterTariffReading(Guid AttemptId, OpenRouterUsageQuote Quote, DateTime FromUtc,
    DateTime UntilUtc, bool Authorized)
{
    public OpenRouterClassificationRoute? ClassificationRoute { get; init; }
    public override string ToString() => nameof(OpenRouterTariffReading);
}

/// <summary>Comprobante local y condiciones originales de la operación a la que se atribuyó.</summary>
public sealed record OpenRouterReceiptReading(OpenRouterUsageQuote Quote, OpenRouterUsageReceipt Receipt,
    bool Authorized, bool Final)
{
    public override string ToString() => nameof(OpenRouterReceiptReading);
}

/// <summary>Lectura local coherente, bajo bloqueo para escribir. La conciliación conserva el período original.</summary>
public sealed record OpenRouterUsageLedger(OpenRouterUsageBudget Budget, OpenRouterUsageScope? Current,
    OpenRouterTariffReading? Tariff, OpenRouterUsageEntry? Entry)
{
    public override string ToString() => nameof(OpenRouterUsageLedger);
}
