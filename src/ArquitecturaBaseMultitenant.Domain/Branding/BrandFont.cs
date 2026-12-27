using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Branding;

/// <summary>Clave cerrada de la letra elegida para la marca de una organización, con Inter como opción por defecto.</summary>
public sealed class BrandFont : ValueObject
{
    public const string InterKey = "inter";
    public const string PublicSansKey = "public-sans";
    public const string IbmPlexSansKey = "ibm-plex-sans";
    public const string SourceSans3Key = "source-sans-3";
    public const string HankenGroteskKey = "hanken-grotesk";
    public const string NunitoSansKey = "nunito-sans";
    public const string PoppinsKey = "poppins";

    private static readonly string[] OrderedKeys =
    [
        InterKey,
        PublicSansKey,
        IbmPlexSansKey,
        SourceSans3Key,
        HankenGroteskKey,
        NunitoSansKey,
        PoppinsKey,
    ];

    private static readonly HashSet<string> AllowedKeys = new(OrderedKeys, StringComparer.Ordinal);

    private BrandFont(string key)
    {
        Key = key;
    }

    public static BrandFont Default { get; } = new(InterKey);

    public static IReadOnlyList<string> AllKeys => OrderedKeys;

    public string Key { get; }

    public static Result<BrandFont> Create(string? key)
    {
        if (string.IsNullOrEmpty(key) || !AllowedKeys.Contains(key))
        {
            return BrandErrors.FontUnknown;
        }

        return new BrandFont(key);
    }

    public static BrandFont ResolveOrDefault(string? key) =>
        key is not null && AllowedKeys.Contains(key) ? new BrandFont(key) : Default;

    public override string ToString() => Key;

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Key;
    }
}
