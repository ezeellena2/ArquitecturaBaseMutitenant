using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>El estado público no incluye la clave, ni siquiera protegida. La prueba solo devuelve una referencia temporal.</summary>
public sealed record JiraConnectionResponse(uint Version, bool Configured, string? Site, Email? Email,
    DateTime? LastTestedAtUtc, bool? LastTestSucceeded, DateTime? ChangedAtUtc, string? ChangedBy)
{
    public override string ToString() => nameof(JiraConnectionResponse);
}

public sealed record JiraConnectionTestResponse(bool Success, string Site, Email Email, DateTime TestedAtUtc, Guid? TestId, uint Version,
    JiraPermissionsResponse? Permissions = null)
{
    public override string ToString() => nameof(JiraConnectionTestResponse);
}

/// <summary>
/// Lo que la cuenta puede hacer en el proyecto del consumidor, sin nombrarlo. Si <see cref="Conclusive"/> es falso no se pudo
/// comprobar y los demás van vacíos. Acredita permisos de proyecto, no cada pedido, tipo o transición.
/// </summary>
public sealed record JiraPermissionsResponse(bool Conclusive, bool? Browse, bool? Create, bool? Comment, bool? Transition)
{
    public static JiraPermissionsResponse Unknown { get; } = new(false, null, null, null, null);
}

/// <summary>Solo entre el servicio y el cliente de Jira. La clave nunca se escribe en un registro.</summary>
public sealed record JiraAccountProbe(string Site, Email Email, string ApiKey, string? ExpectedAccountId)
{
    public override string ToString() => nameof(JiraAccountProbe);
}

/// <summary>Sin identidad no hay permisos: <see cref="Permissions"/> solo llega con la cuenta esperada y un proyecto.</summary>
public sealed record JiraAccountCheck(string? AccountId, JiraPermissionsResponse? Permissions)
{
    public static JiraAccountCheck Rejected { get; } = new(null, null);
    public override string ToString() => nameof(JiraAccountCheck);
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
