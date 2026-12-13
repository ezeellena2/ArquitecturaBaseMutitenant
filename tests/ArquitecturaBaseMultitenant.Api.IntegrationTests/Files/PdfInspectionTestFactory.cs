using ArquitecturaBaseMultitenant.Infrastructure.Files;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

internal static class PdfInspectionTestFactory
{
    internal static BoundedPdfReader CreateReader(TimeSpan? deadline = null) => new(typeof(Program).Assembly.Location, deadline);

    internal static FileContentInspector CreateInspector() => new(CreateReader());
}
