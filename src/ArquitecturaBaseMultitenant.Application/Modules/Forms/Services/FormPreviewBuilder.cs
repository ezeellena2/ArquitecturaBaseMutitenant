using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Prepara y solicita la vista oficial interactiva de una versión publicada sin abrir transacción ni guardar nada (E14, §6.5 y B7):
/// incluye las primeras 20 opciones activas de cada catálogo solo si quien consulta tiene <c>formcatalogs.read</c>, en el idioma actual,
/// y de los catálogos de contactos y de miembros, solo lo que le dejan ver sus permisos (<see cref="FormPreviewSampleAccess"/>).
/// </summary>
internal sealed class FormPreviewBuilder(
    IFormReader reader,
    FormOfferBuilder offerBuilder,
    IStructuredFormChannel channel,
    FormCatalogFiltersPolicy filtersPolicy,
    ICurrentUser currentUser,
    IFormMetaCallQuotaService metaCallQuota)
{
    public async Task<Result<StructuredFormVersion>> LoadPublishedVersionAsync(Guid formId, Guid versionId, CancellationToken ct)
    {
        if (!await reader.ExistsAsync(formId, ct)) return FormDefinitionErrors.NotFound;

        var stored = await reader.FindPublishedVersionAsync(formId, versionId, ct);
        if (stored is null || stored.AppOnly || !channel.IsAvailable) return FormPublicationErrors.PreviewNotAvailable;

        return FormStructuredVersionBuilder.ToStructuredVersion(stored);
    }

    public async Task<Result<FormPreviewLinkResponse>> RequestPreviewAsync(StructuredFormVersion version, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(version);

        // Pedir la vista a Meta gasta del cupo de llamadas de la organización, como publicar (E14, §6.5).
        var admitted = await metaCallQuota.AdmitAsync(ct);
        if (admitted.IsFailure) return admitted.Error;

        var access = await filtersPolicy.DecidePreviewSampleAccessAsync(ct);
        var culture = CultureInfo.CurrentUICulture.Name is { Length: > 0 } current ? current : "es";

        var samples = await offerBuilder.BuildPreviewSamplesAsync(version, currentUser.UserId, access, culture, ct);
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
