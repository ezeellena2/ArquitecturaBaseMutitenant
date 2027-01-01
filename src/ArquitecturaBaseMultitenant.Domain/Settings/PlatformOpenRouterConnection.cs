namespace ArquitecturaBaseMultitenant.Domain.Settings;

/// <summary>Estado inmutable de la credencial de Plataforma. Una comprobación no reemplaza la clave vigente.</summary>
public sealed record PlatformOpenRouterConnection(string ProtectedKey, Guid ChangedBy, DateTime ChangedAtUtc,
    DateTime LastTestedAtUtc, bool LastTestSucceeded)
{
    public const string SingletonIdValue = "00000000-0000-0000-0000-000000000022";
    public static readonly Guid SingletonId = new(SingletonIdValue);
    public static readonly Guid ProtectionScope = new("b310923e-cdf7-4442-99c1-a9a856fe815c");
    public const int MaxKeyLength = 4096;

    public static bool IsUsableKey(string key) =>
        key.Length is > 0 and <= MaxKeyLength && key.All(c => c is >= '!' and <= '~');

    public override string ToString() => nameof(PlatformOpenRouterConnection);
}
