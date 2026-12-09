using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

internal sealed class LocalFileStorageStatus(IHostEnvironment environment) : IFileStorageStatus
{
    public bool IsConfigured => environment.IsDevelopment() || environment.IsEnvironment("Testing");
}
