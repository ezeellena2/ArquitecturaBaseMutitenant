using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using Microsoft.AspNetCore.DataProtection;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;

/// <summary>
/// Sella y abre el borrador y el comprobante de una revisión con las claves que comparten todas las copias. Cada uno tiene su
/// propósito. El comprobante no frena a la IA por sí solo: con el borrador, cualquiera que pueda llamar a confirmar lo pide. Lo que
/// la frena es que su programa no le deje ver el borrador ni llamar a esa herramienta, y eso se comprueba antes de prender confirmar.
/// </summary>
internal sealed class McpReviewReceiptProtector(IDataProtectionProvider protection, ICurrentUser currentUser, ITenantContext tenant)
{
    /// <summary>Cuánto vale lo revisado, contado desde que se revisó, antes de tener que mirarlo de nuevo.</summary>
    internal static readonly TimeSpan Validity = TimeSpan.FromMinutes(30);

    private readonly IDataProtector _drafts = protection.CreateProtector("Integrations.Views.Draft.v1");
    private readonly IDataProtector _receipts = protection.CreateProtector("Integrations.Views.Receipt.v1");

    internal string SealDraft(McpSealedReview review) => _drafts.Protect(JsonSerializer.Serialize(review));

    internal string SealReceipt(McpSealedReview review) => _receipts.Protect(JsonSerializer.Serialize(review));

    internal McpSealedReview? OpenDraft(string? value) => Open(_drafts, value);

    internal McpSealedReview? OpenReceipt(string? value) => Open(_receipts, value);

    // Uno de otra organización o de otra credencial es como si no existiera. El vencimiento lo mira quien lo usa.
    private McpSealedReview? Open(IDataProtector protector, string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > McpViewCatalog.MaxSealLength) return null;
        try
        {
            return JsonSerializer.Deserialize<McpSealedReview>(protector.Unprotect(value)) is { } review
                && review.TenantId != Guid.Empty && review.TenantId == tenant.TenantId
                && review.CredentialId != Guid.Empty && review.CredentialId == currentUser.IntegrationCredentialId ? review : null;
        }
        catch (CryptographicException) { return null; }
        catch (JsonException) { return null; }
    }
}
