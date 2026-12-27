using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Tenancy;

/// <summary>Empresa administrada dentro de una organización; sus datos siguen el tenant activo.</summary>
public sealed class Company : Entity, ITenantOwned, IAuditable, IVersioned
{
    private Company()
    {
        Name = string.Empty;
        TimeZoneId = string.Empty;
    }

    private Company(string name, TaxId? taxId, string timeZoneId)
    {
        Name = name;
        SetTaxId(taxId);
        TimeZoneId = timeZoneId;
    }

    private Company(Guid id, string name, TaxId? taxId, string timeZoneId) : base(id)
    {
        Name = name;
        SetTaxId(taxId);
        TimeZoneId = timeZoneId;
    }

    public string Name { get; private set; }

    public string? TaxCountry { get; private set; }

    public string? TaxType { get; private set; }

    public string? TaxNumber { get; private set; }

    public TaxId? TaxId => TaxCountry is null || TaxType is null || TaxNumber is null
        ? null : TaxId.Restore(TaxCountry, TaxType, TaxNumber);

    public string TimeZoneId { get; private set; }

    public CompanyStatus Status { get; private set; } = CompanyStatus.Active;

    public Guid TenantId { get; private set; }

    public uint Version { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime? ModifiedAtUtc { get; private set; }

    public Guid? ModifiedBy { get; private set; }

    public static Result<Company> Create(string? name, TaxId? taxId, string? timeZoneId)
    {
        var validation = Validate(name, timeZoneId);
        if (validation.IsFailure) return validation.Error;
        return new Company(IdentifierNormalizer.CollapseWhitespace(name!), taxId, timeZoneId!.Trim());
    }

    public static Result<Company> Create(Guid id, string? name, TaxId? taxId, string? timeZoneId)
    {
        if (id == Guid.Empty) throw new ArgumentException("A company ID is required.", nameof(id));
        var validation = Validate(name, timeZoneId);
        if (validation.IsFailure) return validation.Error;
        return new Company(id, IdentifierNormalizer.CollapseWhitespace(name!), taxId, timeZoneId!.Trim());
    }

    public Result Update(string? name, TaxId? taxId, string? timeZoneId)
    {
        var validation = Validate(name, timeZoneId);
        if (validation.IsFailure) return validation;
        Name = IdentifierNormalizer.CollapseWhitespace(name!);
        SetTaxId(taxId);
        TimeZoneId = timeZoneId!.Trim();
        return Result.Success();
    }

    public void SetStatus(CompanyStatus status)
    {
        if (!Enum.IsDefined(status)) throw new ArgumentOutOfRangeException(nameof(status));
        Status = status;
    }

    private static Result Validate(string? name, string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(name)) return CompanyErrors.NameRequired;
        if (IdentifierNormalizer.CollapseWhitespace(name).Length > TextLimits.OrganizationName) return CompanyErrors.NameTooLong;
        if (string.IsNullOrWhiteSpace(timeZoneId)) return CompanyErrors.TimeZoneRequired;
        return Result.Success();
    }

    private void SetTaxId(TaxId? taxId)
    {
        TaxCountry = taxId?.Country;
        TaxType = taxId?.Type;
        TaxNumber = taxId?.Number;
    }
}
