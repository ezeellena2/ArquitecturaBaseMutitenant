using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAuthoringUploadPolicy(AssistantAccessPolicy access, IAssistantConfigurationPolicy configuration,
    ICapabilityReadOnlyScope readOnly)
{
    internal Task<bool> IsAllowedAsync(string mediaType, CancellationToken ct) => access.CanExecuteAsync(Access.Business,
        [mediaType == FileMediaTypes.WordOpenXml ? Permissions.Forms.Manage : Permissions.Forms.CatalogsManage], null, ct, "forms");

    internal async Task<Result> CheckAsync(string mediaType, CancellationToken ct)
    {
        if (!await IsAllowedAsync(mediaType, ct)) return AssistantErrors.AttachmentUnsupportedType;
        var resolved = await configuration.ResolveAuthoringAsync(ct);
        return resolved.IsSuccess ? Result.Success() : resolved.Error;
    }

    internal async Task<Result> InspectWordAsync(Stream content, CancellationToken ct)
    {
        var result = await readOnly.RunAsync<IStructuredAuthoring, Result<StructuredAuthoringPreparedExample>>(
            (authoring, token) => authoring.PrepareExampleAsync(FileMediaTypes.WordOpenXml, content, false, token), ct);
        return result.IsSuccess ? Result.Success() : result.Error;
    }

    internal async Task<Result> InspectAsync(string fileName, Stream content, CancellationToken ct)
    {
        var read = await readOnly.RunAsync<IStructuredAuthoring, Result<StructuredAuthoringSpreadsheetSample>>(
            (authoring, token) => authoring.ReadSpreadsheetAsync(fileName, content, token), ct);
        return read.IsSuccess ? Result.Success() : read.Error;
    }
}
