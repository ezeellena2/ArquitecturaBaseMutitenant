using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public sealed class FormTemplateCategory : Entity, IGlobalSecurityAudited, IVersioned
{
    private FormTemplateCategory() { }
    SecurityEventType IGlobalSecurityAudited.SecurityEventType => SecurityEventType.PlatformSettingsChanged;
    Guid? IGlobalSecurityAudited.SecurityEventTargetTenantId => null;

    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public int Position { get; private set; }

    public static Result<FormTemplateCategory> Create(string? name, int position)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(position, 1);
        var category = new FormTemplateCategory { Position = position };
        var renamed = category.Rename(name);
        if (renamed.IsFailure) return renamed.Error;
        return category;
    }

    public Result Rename(string? name)
    {
        var label = name?.Trim();
        if (string.IsNullOrEmpty(label)) return FormTemplateErrors.Incomplete;
        if (label.Length > FormTemplateLimits.CategoryName) return FormTemplateErrors.Invalid;
        Name = label;
        return Result.Success();
    }

    public void SwapPosition(FormTemplateCategory other)
    {
        ArgumentNullException.ThrowIfNull(other);
        (Position, other.Position) = (other.Position, Position);
    }
}
