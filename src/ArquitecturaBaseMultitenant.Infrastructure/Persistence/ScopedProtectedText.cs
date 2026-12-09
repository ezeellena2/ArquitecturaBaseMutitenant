using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence;

/// <summary>Usa el contexto de la operación, el mismo que fija app.tenant_id. El propósito identifica la familia del dato.</summary>
internal static class ScopedProtectedText
{
    public const string PlatformSubpurpose = "platform";

    public static byte[]? Protect(string purpose, ProtectedTextScope scope, string? value) =>
        value is null ? null : Protector(purpose, scope).Protect(Encoding.UTF8.GetBytes(value));

    public static string? Unprotect(string purpose, ProtectedTextScope scope, byte[]? value)
    {
        if (value is null) return null;
        var protector = Protector(purpose, scope);
        try
        {
            return Encoding.UTF8.GetString(protector.Unprotect(value));
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static IDataProtector Protector(string purpose, ProtectedTextScope scope)
    {
        var context = PersistenceOperation.Current
            ?? throw new InvalidOperationException("Protected text can be converted only within its database operation.");
        var provider = context.GetService<IDbContextOptions>().FindExtension<CoreOptionsExtension>()?.ApplicationServiceProvider
            ?.GetService<IDataProtectionProvider>()
            ?? throw new InvalidOperationException("Protected text needs the data protection of the application.");
        return scope switch
        {
            ProtectedTextScope.Organization => provider.CreateProtector(purpose, (context.ActiveTenantId
                ?? throw new InvalidOperationException("An organization's protected text requires its active scope.")).ToString("N")),
            ProtectedTextScope.Platform => provider.CreateProtector(purpose, PlatformSubpurpose),
            ProtectedTextScope.Shared => provider.CreateProtector(purpose),
            _ => throw new ArgumentOutOfRangeException(nameof(scope)),
        };
    }
}

internal enum ProtectedTextScope { Organization, Platform, Shared }
