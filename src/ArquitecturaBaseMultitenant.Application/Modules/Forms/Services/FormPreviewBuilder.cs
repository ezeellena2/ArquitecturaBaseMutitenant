using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Prepara y solicita la vista oficial interactiva de una versión publicada sin abrir transacción ni guardar nada (E14, §6.5 y B7):
/// incluye las primeras 20 opciones activas de cada catálogo solo si quien consulta tiene <c>formcatalogs.read</c>, en el idioma actual.
/// </summary>
internal sealed class FormPreviewBuilder(
    IFormReader reader,
    FormOfferBuilder offerBuilder,
    IStructuredFormChannel channel,
    IPermissionService permissions,
    ICurrentUser currentUser)
{
    public async Task<Result<StructuredFormVersion>> LoadPublishedVersionAsync(Guid formId, Guid versionId, CancellationToken ct)
    {
        if (!await reader.ExistsAsync(formId, ct)) return FormDefinitionErrors.NotFound;

        var stored = await reader.FindPublishedVersionAsync(formId, versionId, ct);
        if (stored is null || !channel.IsAvailable) return FormPublicationErrors.PreviewNotAvailable;

        return FormVersionCreator.ToStructuredVersion(stored);
    }

    public async Task<Result<FormPreviewLinkResponse>> RequestPreviewAsync(StructuredFormVersion version, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(version);

        var viewerUserId = currentUser.UserId;
        var canReadCatalogs = viewerUserId is { } userId
            && await permissions.HasPermissionAsync(userId, Permissions.Forms.CatalogsRead, ct);
        var culture = CultureInfo.CurrentUICulture.Name is { Length: > 0 } current ? current : "es";

        var samples = await offerBuilder.BuildPreviewSamplesAsync(version, viewerUserId, canReadCatalogs, culture, ct);
        var preview = await channel.GetPreviewAsync(new StructuredPreviewRequest(version.VersionId, culture, samples, version), ct);
        if (preview.IsFailure)
        {
            return preview.Error.Type == ErrorType.NotFound
                ? FormPublicationErrors.PreviewNotAvailable
                : preview.Error;
        }

        return new FormPreviewLinkResponse(preview.Value.Url, preview.Value.ExpiresAtUtc);
    }
}
