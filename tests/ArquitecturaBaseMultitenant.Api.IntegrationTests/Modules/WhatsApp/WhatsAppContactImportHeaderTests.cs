using System.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Phones;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Verifica que <see cref="WhatsAppContactImportResolver"/> reconozca encabezados con espacios repetidos y diacríticos
/// descompuestos (<c>FormD</c>) a través de <c>SpreadsheetHeaderNormalizer</c>.
/// </summary>
public sealed class WhatsAppContactImportHeaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Headers_with_extra_spaces_and_decomposed_accents_are_recognized()
    {
        var resolver = new WhatsAppContactImportResolver(new StubSpreadsheet(), new LibPhoneNumberParser(),
            new StubSettings(), new JsonReferenceDataCatalog());
        var request = new ImportWhatsAppContactsRequest("contactos.csv", "text/csv", new MemoryStream(Encoding.UTF8.GetBytes("x")), null);

        var result = await resolver.ResolveAsync(request, Ct);

        Assert.True(result.IsSuccess);
        var row = Assert.Single(result.Value.Valid);
        Assert.Equal("Ana", row.Name);
        Assert.Equal("+5491155551234", row.WaId.Value);
        Assert.True(row.AcceptsPromotions);
    }

    private sealed class StubSpreadsheet : IWhatsAppContactSpreadsheet
    {
        public byte[] WriteSample(string sheetName, IReadOnlyList<string> headers, IReadOnlyList<string> example) => [];

        public Task<WhatsAppSpreadsheet?> ReadAsync(string? fileName, Stream content, int maxRows, CancellationToken ct) =>
            Task.FromResult<WhatsAppSpreadsheet?>(new(
                ["  Nombre ", "Tele\u0301fono", "  Acepta   promociones  "],
                [new(2, ["Ana", "+5491155551234", "  Si\u0301 "])]));
    }

    private sealed class StubSettings : ITenantSettingsReader
    {
        public Task<TenantSettingsRow?> FindCurrentAsync(CancellationToken cancellationToken) =>
            Task.FromResult<TenantSettingsRow?>(null);
    }
}
