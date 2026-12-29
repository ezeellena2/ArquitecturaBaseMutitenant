using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Branding;

/// <summary>La elección de la organización. Cada campo queda separado para mostrar su cambio en la auditoría.</summary>
public sealed class OrganizationBrand : Entity, ITenantOwned, IAuditable, IVersioned
{
    private OrganizationBrand() { }

    public Guid TenantId { get; private set; }
    public string? Primary { get; private set; }
    public string? Menu { get; private set; }
    public string? MenuAccent { get; private set; }
    public string? TopBar { get; private set; }
    public string? Header { get; private set; }
    public string? AlternateRow { get; private set; }
    public string Font { get; private set; } = BrandFont.InterKey;
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    public static OrganizationBrand Create(BrandColorChoices colors, BrandFont font)
    {
        var brand = new OrganizationBrand();
        brand.Update(colors, font);
        return brand;
    }

    public void Update(BrandColorChoices colors, BrandFont font)
    {
        ArgumentNullException.ThrowIfNull(colors);
        ArgumentNullException.ThrowIfNull(font);
        Primary = colors.Primary?.Value;
        Menu = colors.Menu?.Value;
        MenuAccent = colors.MenuAccent?.Value;
        TopBar = colors.TopBar?.Value;
        Header = colors.Header?.Value;
        AlternateRow = colors.AlternateRow?.Value;
        Font = font.Key;
    }

    public bool Matches(BrandColorChoices colors, BrandFont font) =>
        Primary == colors.Primary?.Value && Menu == colors.Menu?.Value && MenuAccent == colors.MenuAccent?.Value
        && TopBar == colors.TopBar?.Value && Header == colors.Header?.Value && AlternateRow == colors.AlternateRow?.Value
        && Font == font.Key;
}
