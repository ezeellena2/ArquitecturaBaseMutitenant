using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Un archivo guardado en una posición de una pregunta de una respuesta sellada.</summary>
public sealed class FormRecordFile : ITenantOwned
{
    private FormRecordFile() { }

    public Guid TenantId { get; private set; }
    public Guid RecordId { get; private set; }
    public Guid FieldId { get; private set; }
    public short Position { get; private set; }
    public Guid FileId { get; private set; }

    public static FormRecordFile Create(Guid recordId, Guid fieldId, short position, Guid fileId) => new()
    {
        RecordId = recordId,
        FieldId = fieldId,
        Position = position,
        FileId = fileId,
    };
}
