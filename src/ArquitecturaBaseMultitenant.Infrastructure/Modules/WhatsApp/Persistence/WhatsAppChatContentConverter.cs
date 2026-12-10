using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>ADR 0065: conserva los propósitos de chat y vínculos al compartir el cifrado de texto de la operación activa.</summary>
internal sealed class WhatsAppChatContentConverter : ValueConverter<string?, byte[]?>
{
    internal const string ChatPurpose = "ArquitecturaBaseMultitenant.WhatsApp.ChatContent.v1";
    internal const string LinkedPurpose = "ArquitecturaBaseMultitenant.WhatsApp.LinkedContent.v1";
    private const string ProvisionalFileNamePurpose = "ArquitecturaBaseMultitenant.WhatsApp.ProvisionalFileName.v1";
    internal const string PlatformSubpurpose = ScopedProtectedText.PlatformSubpurpose;

    private WhatsAppChatContentConverter(Expression<Func<string?, byte[]?>> protect, Expression<Func<byte[]?, string?>> unprotect)
        : base(protect, unprotect)
    {
    }

    public static WhatsAppChatContentConverter Organization { get; } = For(ChatPurpose, ProtectedTextScope.Organization);
    public static WhatsAppChatContentConverter Platform { get; } = For(ChatPurpose, ProtectedTextScope.Platform);
    public static WhatsAppChatContentConverter OrganizationFileName { get; } = For(ProvisionalFileNamePurpose, ProtectedTextScope.Organization);
    public static WhatsAppChatContentConverter PlatformFileName { get; } = For(ProvisionalFileNamePurpose, ProtectedTextScope.Platform);
    public static WhatsAppChatContentConverter Linked { get; } = For(LinkedPurpose, ProtectedTextScope.Shared);

    private static WhatsAppChatContentConverter For(string purpose, ProtectedTextScope scope) =>
        new(value => ScopedProtectedText.Protect(purpose, scope, value), value => ScopedProtectedText.Unprotect(purpose, scope, value));
}
