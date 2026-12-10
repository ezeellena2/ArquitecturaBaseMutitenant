using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>El máximo global de archivo para las próximas versiones de las organizaciones.</summary>
public sealed class FormPlatformSettings : Entity, IGlobalSecurityAudited, IVersioned
{
    public const string SingletonIdValue = "00000000-0000-0000-0000-000000000019";
    public static readonly Guid SingletonId = new(SingletonIdValue);

    private FormPlatformSettings() : base(SingletonId) { }

    SecurityEventType IGlobalSecurityAudited.SecurityEventType => SecurityEventType.PlatformSettingsChanged;
    Guid? IGlobalSecurityAudited.SecurityEventTargetTenantId => null;

    public short MaxFileMiB { get; private set; } = FormFileLimits.DefaultFileMiB;
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    public static FormPlatformSettings Create() => new();

    public Result Update(int maxFileMiB)
    {
        if (maxFileMiB is < FormFileLimits.MinFileMiB or > FormFileLimits.MaxFileMiB)
            return FormSettingsErrors.Invalid;
        MaxFileMiB = (short)maxFileMiB;
        return Result.Success();
    }
}
