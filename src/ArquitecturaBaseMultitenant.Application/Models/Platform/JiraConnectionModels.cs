using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>El estado público no incluye la clave, ni siquiera protegida. La prueba solo devuelve una referencia temporal.</summary>
public sealed record JiraConnectionResponse(uint Version, bool Configured, string? Site, Email? Email,
    DateTime? LastTestedAtUtc, bool? LastTestSucceeded, DateTime? ChangedAtUtc, string? ChangedBy)
{
    public override string ToString() => nameof(JiraConnectionResponse);
}

public sealed record JiraConnectionTestResponse(bool Success, string Site, Email Email, DateTime TestedAtUtc, Guid? TestId, uint Version)
{
    public override string ToString() => nameof(JiraConnectionTestResponse);
}

public sealed record TestJiraConnectionRequest(uint? Version, string? Site, string? Email, string? ApiKey)
{
    public override string ToString() => nameof(TestJiraConnectionRequest);
}

public sealed record SaveJiraConnectionRequest(uint? Version, Guid? TestId, string? Reason)
{
    public override string ToString() => nameof(SaveJiraConnectionRequest);
}

/// <summary>Solo entre el servidor y su almacenamiento temporal, ligada al operador y a la sesión que hizo la prueba.</summary>
public sealed record PendingJiraConnection(Guid Id, Guid OperatorId, Guid SessionId, uint Version, string Site,
    Email Email, string AccountId, string ProtectedKey, DateTime TestedAtUtc)
{
    public override string ToString() => nameof(PendingJiraConnection);
}
