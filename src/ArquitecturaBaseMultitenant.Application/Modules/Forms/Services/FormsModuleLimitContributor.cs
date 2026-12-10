using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormsModuleLimitContributor(IFormSettingsReader settings) : IModuleLimitContributor
{
    internal const string MaxFileMiBKey = "forms.maxFileMiB";

    public IReadOnlyList<ModuleLimitDefinition> Limits { get; } =
        [new(MaxFileMiBKey, ModuleLimitKind.Count, FormFileLimits.DefaultFileMiB, FormFileLimits.MinFileMiB)];

    public async Task<ModuleLimitValue> ReadPlatformMaximumAsync(string key, CancellationToken cancellationToken)
    {
        if (key != MaxFileMiBKey) throw new ArgumentException("This limit is not declared by Forms.", nameof(key));
        var platform = await settings.FindPlatformAsync(cancellationToken);
        return new ModuleLimitValue(platform?.MaxFileMiB ?? FormFileLimits.DefaultFileMiB, null);
    }
}
