using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>El máximo de archivo que eligió una organización para sus próximas versiones.</summary>
public sealed class FormOrganizationSettings : Entity, ITenantOwned, IAuditable, IVersioned
{
    private FormOrganizationSettings() { }

    public Guid TenantId { get; private set; }
    public short MaxFileMiB { get; private set; } = FormFileLimits.DefaultFileMiB;
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    public static FormOrganizationSettings Create() => new();

    public Result Update(int maxFileMiB, int ceiling)
    {
        if (maxFileMiB < FormFileLimits.MinFileMiB || maxFileMiB > ceiling)
            return FormSettingsErrors.Invalid;
        MaxFileMiB = (short)maxFileMiB;
        return Result.Success();
    }
}
