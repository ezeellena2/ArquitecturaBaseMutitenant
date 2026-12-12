using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Vínculo del PDF con el archivo del núcleo. La cuenta de la ubicación solo se conserva para su purga.</summary>
public sealed class FormRecordDocument : Entity, ITenantOwned
{
    private FormRecordDocument() { }

    public Guid TenantId { get; private set; }
    public Guid RecordId { get; private set; }
    public Guid ExecutionId { get; private set; }
    public Guid DesignId { get; private set; }
    public Guid FileId { get; private set; }
    public string Culture { get; private set; } = string.Empty;
    public string TimeZoneId { get; private set; } = string.Empty;
    public Guid? LocationAccountId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static FormRecordDocument Create(Guid recordId, Guid executionId, Guid designId, Guid fileId, string culture,
        string timeZoneId, Guid? locationAccountId, DateTime atUtc) => new()
        {
            RecordId = recordId,
            ExecutionId = executionId,
            DesignId = designId,
            FileId = fileId,
            Culture = culture,
            TimeZoneId = timeZoneId,
            LocationAccountId = locationAccountId,
            CreatedAtUtc = atUtc,
        };
}
