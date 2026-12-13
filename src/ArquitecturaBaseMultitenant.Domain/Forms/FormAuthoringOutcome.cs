using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>El recibo del botón de crear o importar; se guarda en la misma unidad que el destino creado.</summary>
public sealed class FormAuthoringOutcome : Entity, ITenantOwned
{
    private FormAuthoringOutcome() { }
    private FormAuthoringOutcome(Guid proposalId) : base(proposalId) { }

    public Guid TenantId { get; private set; }
    public Guid TurnId { get; private set; }
    public Guid? RequestedByUserId { get; private set; }
    public FormAuthoringKind Kind { get; private set; }
    public Guid CreatedId { get; private set; }
    public string Provenance { get; private set; } = "{}";

    public static FormAuthoringOutcome Record(Guid proposalId, Guid turnId, Guid requestedByUserId, FormAuthoringKind kind,
        Guid createdId, FormCatalogProposalChannel channel, DateTime requestedAtUtc)
    {
        if (proposalId == Guid.Empty || turnId == Guid.Empty || requestedByUserId == Guid.Empty || createdId == Guid.Empty)
            throw new ArgumentException("An authoring receipt requires its proposal, turn, requester and destination.");
        if (!Enum.IsDefined(kind) || !Enum.IsDefined(channel) || requestedAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("An authoring receipt requires a valid origin and UTC instant.");
        return new FormAuthoringOutcome(proposalId)
        {
            TurnId = turnId,
            RequestedByUserId = requestedByUserId,
            Kind = kind,
            CreatedId = createdId,
            Provenance = JsonSerializer.Serialize(new { channel = channel.ToString(), requestedAtUtc }),
        };
    }

    public void ClearRequester() => RequestedByUserId = null;
}

public enum FormAuthoringKind { Form, Catalog, CatalogImport }
