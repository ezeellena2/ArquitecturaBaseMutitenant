using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormSettingsResolverTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_document_operation_reads_one_fresh_platform_row_and_applies_its_ceilings()
    {
        var reader = new SettingsReader
        {
            Platform = new(24, 1) { MaxPdfPages = 9, MaxProposedExpiryDays = 20 },
            Organization = new(16, 1) { DocumentLimits = FormDocumentLimits.Defaults with { PdfPages = 8, ProposedExpiryDays = 30 } },
        };
        var resolver = Create(reader);

        var first = await resolver.EffectiveDocumentLimitsAsync(Ct);
        Assert.Equal((8, 20), (first.PdfPages, first.ProposedExpiryDays));
        Assert.Equal(1, reader.PlatformReads);

        reader.Platform = new(18, 2) { MaxPdfPages = 4, MaxProposedExpiryDays = 10 };
        var second = await resolver.EffectiveDocumentLimitsAsync(Ct);
        Assert.Equal((4, 10), (second.PdfPages, second.ProposedExpiryDays));
        Assert.Equal((2, 2), (reader.PlatformReads, reader.OrganizationReads));
    }

    [Fact]
    public async Task Settings_read_keeps_editable_values_and_all_platform_ceilings_from_one_row()
    {
        var reader = new SettingsReader
        {
            Platform = new(12, 2) { MaxPdfPages = 4, MaxProposedExpiryDays = 10 },
            Organization = new(16, 1) { DocumentLimits = FormDocumentLimits.Defaults with { PdfPages = 8, ProposedExpiryDays = 30 } },
        };
        var resolver = Create(reader);

        var response = await resolver.ReadOrganizationAsync(Ct);
        Assert.Equal((16, 8, 30), (response.MaxFileMiB, response.PdfPages, response.ProposedExpiryDays));
        Assert.Equal((12, 4, 10), (response.PlatformMaxFileMiB, response.PlatformPdfPages, response.PlatformProposedExpiryDays));
        Assert.Equal(1, reader.PlatformReads);

        reader.Organization = null;
        reader.Platform = null;
        Assert.Equal(FormDocumentLimits.Defaults, await resolver.EffectiveDocumentLimitsAsync(Ct));
        Assert.Equal(2, reader.PlatformReads);
    }

    private static FormSettingsResolver Create(SettingsReader reader) => new(reader,
        new ModuleLimitResolver([new FormsModuleLimitContributor(reader)]), new FakeTenantContext { TenantId = Guid.NewGuid() });

    private sealed class SettingsReader : IFormSettingsReader
    {
        internal FormPlatformSettingsRow? Platform { get; set; }
        internal FormOrganizationSettingsRow? Organization { get; set; }
        internal int PlatformReads { get; private set; }
        internal int OrganizationReads { get; private set; }

        public Task<FormPlatformSettingsRow?> FindPlatformAsync(CancellationToken ct)
        {
            PlatformReads++;
            return Task.FromResult(Platform);
        }

        public Task<FormOrganizationSettingsRow?> FindOrganizationAsync(CancellationToken ct)
        {
            OrganizationReads++;
            return Task.FromResult(Organization);
        }
    }
}
