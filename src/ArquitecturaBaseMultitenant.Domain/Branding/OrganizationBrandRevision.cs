using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Branding;

/// <summary>Una elección recuperable. La auditoría registra solo el cambio a la marca vigente.</summary>
public sealed class OrganizationBrandRevision : Entity, ITenantOwned
{
    private OrganizationBrandRevision() { }

    public Guid TenantId { get; private set; }
    public Guid BrandId { get; private set; }
    public int Number { get; private set; }
    public DateTime SavedAtUtc { get; private set; }
    public Guid? SavedByUserId { get; private set; }
    public Guid? SavedByIntegrationCredentialId { get; private set; }
    public string? Primary { get; private set; }
    public string? Menu { get; private set; }
    public string? MenuAccent { get; private set; }
    public string? TopBar { get; private set; }
    public string? Header { get; private set; }
    public string? AlternateRow { get; private set; }
    public string Font { get; private set; } = BrandFont.InterKey;

    public static OrganizationBrandRevision Seal(OrganizationBrand brand, int number, Guid? userId,
        Guid? integrationCredentialId, DateTime atUtc)
    {
        ArgumentNullException.ThrowIfNull(brand);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        if (userId == Guid.Empty || integrationCredentialId == Guid.Empty
            || (userId.HasValue && integrationCredentialId.HasValue))
            throw new ArgumentException("A revision has at most one author.", nameof(userId));

        return new OrganizationBrandRevision
        {
            BrandId = brand.Id,
            Number = number,
            SavedAtUtc = atUtc,
            SavedByUserId = userId,
            SavedByIntegrationCredentialId = integrationCredentialId,
            Primary = brand.Primary,
            Menu = brand.Menu,
            MenuAccent = brand.MenuAccent,
            TopBar = brand.TopBar,
            Header = brand.Header,
            AlternateRow = brand.AlternateRow,
            Font = brand.Font,
        };
    }

    public bool IsFromSameIntegration(Guid? credentialId) =>
        credentialId.HasValue && credentialId == SavedByIntegrationCredentialId;
}
