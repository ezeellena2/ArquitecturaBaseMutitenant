using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppChatFileUseContributor : IFileUseContributor
{
    public IReadOnlyList<FileUseDefinition> Uses { get; } = [WhatsAppChatMediaPolicy.Definition];
}
