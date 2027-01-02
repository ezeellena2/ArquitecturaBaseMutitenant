using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

public sealed class AssistantTurn : AssistantTurnBase, ITenantOwned, IGrowsWithoutBound
{
    private AssistantTurn() { }
    public Guid TenantId { get; private set; }

    /// <summary>
    /// Lo que consultó la respuesta de un canal, para volver a autorizarlo antes de entregarla: claves, permisos, empresas y huellas,
    /// nunca el contenido. Nulo en la app, en los turnos de antes y si no se pudo sellar completo.
    /// </summary>
    public string? ChannelReads { get; private set; }
    public const int MaxChannelReadsLength = 32 * 1024;

    public void SealChannelReads(string reads)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reads);
        if (ChannelReads is not null) throw new InvalidOperationException("The reads of a reply are sealed once.");
        if (reads.Length <= MaxChannelReadsLength) ChannelReads = reads;
    }

    public static AssistantTurn Create(Guid conversationId, DateTime nowUtc)
    {
        var row = new AssistantTurn();
        row.Initialize(conversationId, nowUtc);
        return row;
    }
}
