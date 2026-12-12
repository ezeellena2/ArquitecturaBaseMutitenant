using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormsContractExamplesTests
{
    private async Task RecordLibraryPlatformExamplesAsync()
    {
        await using var isolated = new ApiFactory { BackgroundJobs = false };
        await isolated.InitializeAsync();
        await PlatformFormTemplatesTests.RecordPlatformExamplesAsync(isolated, _recorder);
    }
}
