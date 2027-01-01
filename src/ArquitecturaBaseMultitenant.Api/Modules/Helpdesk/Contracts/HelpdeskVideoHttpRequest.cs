namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;

/// <summary>La renovación solo nombra el permiso anterior. El servidor determina dueño, uso y vencimiento.</summary>
public sealed record HelpdeskVideoHttpRequest(long ByteLength, string MediaType, Guid? PreviousGrantId = null)
{
    public override string ToString() => nameof(HelpdeskVideoHttpRequest);
}
