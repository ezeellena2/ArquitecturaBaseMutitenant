using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// En qué va el retiro de WhatsApp de un formulario dado de baja (E17), sobre todas sus versiones con Flow: prima
/// <see cref="NeedsAttention"/>, después <see cref="Uncertain"/> y después <see cref="Pending"/>.
/// </summary>
public enum FormRetirementState
{
    Pending,
    Uncertain,
    Deprecated,
    NeedsAttention,
}

/// <summary>
/// El retiro de WhatsApp de un formulario dado de baja (E17): su estado y, ya retirado, cuándo. Es <c>null</c> en un formulario
/// activo o que nunca tuvo un Flow.
/// </summary>
public sealed record FormRetirementResponse(FormRetirementState State, DateTime? DeprecatedAtUtc)
{
    public override string ToString() => nameof(FormRetirementResponse);
}

/// <summary>
/// Lo que muestran los diálogos de dar de baja y de borrar, leído al abrirlos (<c>GET …/{id}/lifecycle</c>, E17): los envíos
/// abiertos y el vencimiento más lejano, las respuestas (<c>null</c> sin <c>formrecords.read</c>) y el retiro de WhatsApp.
/// </summary>
public sealed record FormLifecycleResponse(int OpenSends, DateTime? LastExpiresAtUtc, int? RecordCount,
    FormRetirementResponse? Retirement)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? HasFiles { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PendingApprovals { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? HasWorkflow { get; init; }

    public bool AppOnly { get; init; }
    public bool LoadsInApp { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? AssistantOffers { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? IncomingSuggestions { get; init; }

    public override string ToString() => nameof(FormLifecycleResponse);
}

/// <summary>Lo que devuelve dar de baja un formulario (<c>POST …/{id}/deactivation</c>, E17): cuándo quedó dado de baja.</summary>
public sealed record FormDeactivationResponse(DateTime DeactivatedAtUtc)
{
    public override string ToString() => nameof(FormDeactivationResponse);
}

/// <summary>
/// Quién dio de baja un formulario y cuándo, en su detalle (E17); sin dato de la persona, «Persona sin información».
/// </summary>
public sealed record FormDeactivatedResponse(string ByName, DateTime AtUtc)
{
    public override string ToString() => nameof(FormDeactivatedResponse);
}

/// <summary>
/// La propuesta para copiar un formulario (<c>GET …/{id}/copy-proposal</c>, E17): «&lt;nombre&gt; (copia)» en la cultura del pedido,
/// cortado para entrar en 80, y el primer prefijo libre desde el original, contando los borrados.
/// </summary>
public sealed record FormCopyProposalResponse(string Name, string Prefix)
{
    public override string ToString() => nameof(FormCopyProposalResponse);
}
