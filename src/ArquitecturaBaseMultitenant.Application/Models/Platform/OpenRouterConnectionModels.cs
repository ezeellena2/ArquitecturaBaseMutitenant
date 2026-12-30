namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>Estado administrativo de la conexión general. No contiene credenciales ni datos de facturación.</summary>
public sealed record OpenRouterConnectionResponse(uint Version, bool Configured, DateTime? LastTestedAtUtc,
    bool? LastTestSucceeded, DateTime? ChangedAtUtc);

public sealed record OpenRouterConnectionTestResponse(bool Success, DateTime TestedAtUtc, Guid? TestId)
{
    public override string ToString() => nameof(OpenRouterConnectionTestResponse);
}

public sealed record TestOpenRouterConnectionRequest(uint? Version, string? ApiKey)
{
    public override string ToString() => nameof(TestOpenRouterConnectionRequest);
}

public sealed record SaveOpenRouterConnectionRequest(uint? Version, Guid? TestId, string? Reason)
{
    public override string ToString() => nameof(SaveOpenRouterConnectionRequest);
}

/// <summary>Solo para uso interno entre el servicio y el almacén de comprobantes temporales.</summary>
public sealed record PendingOpenRouterConnection(Guid Id, Guid OperatorId, Guid SessionId, uint Version,
    string ProtectedKey, DateTime TestedAtUtc)
{
    public override string ToString() => nameof(PendingOpenRouterConnection);
}
