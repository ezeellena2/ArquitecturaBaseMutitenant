using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormsFileUseContributor : IFileUseContributor
{
    public IReadOnlyList<FileUseDefinition> Uses { get; } =
    [
        new(StructuredAnswerRules.RecordFileUse, StructuredAnswerRules.PhotoMediaTypes
            .Union(StructuredAnswerRules.DocumentMediaTypes, StringComparer.Ordinal)
            .ToDictionary(type => type, _ => (long?)null, StringComparer.Ordinal),
            CreateImageThumbnail: true),
    ];
}
