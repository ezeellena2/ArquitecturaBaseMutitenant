using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using Microsoft.OpenApi;
using Contract = ArquitecturaBaseMultitenant.Api.OpenApi.HttpContractDocumentation;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;

/// <summary>Documenta el transporte privado del video sin incluir pruebas de reproducción ni ubicaciones del almacén.</summary>
internal sealed partial class HelpdeskContractContributor
{
    private const string Videos = Organization + "/videos";
    private const string Block = Videos + "/{grantId}/blocks/{n}";
    private const string Complete = Videos + "/{grantId}/complete";
    private const string Playback = Capture + "/playback";
    private const string PlaybackRead = " Para video, enviá la cookie de playback y el token de la misma sesión en cada rango.";

    private static bool RequiresKey(string path, HttpMethod method) => method == HttpMethod.Post
        && path is not (Similar or Complete) && !path.EndsWith(Playback, StringComparison.Ordinal);

    private static OpenApiMediaType Binary() =>
        new() { Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" } };

    private static void DescribeVideo(OpenApiDocument document)
    {
        LimitCollection(document, nameof(HelpdeskVideoLimitsResponse), "mediaTypes", 1);
        RequireField(document, nameof(HelpdeskVideoHttpRequest), "byteLength", JsonSchemaType.Integer);
        RequireField(document, nameof(HelpdeskVideoHttpRequest), "mediaType", JsonSchemaType.String, 1);
        string[] requester = [Permissions.Helpdesk.Request];
        Api(document, Videos, HttpMethod.Post, requester,
            "Reservá un video MP4. Para renovar, indicá previousGrantId. Si cambia grantId, volvé a subir todas las partes.",
            HelpdeskContractExamples.Video);
        Api(document, Block, HttpMethod.Put, requester,
            "Subí los bytes de una parte desde el índice cero. Usá blockBytes del contrato de límites, salvo la última parte.", null);
        Api(document, Complete, HttpMethod.Post, requester,
            "Verifica el video completo y sella la reserva una sola vez. Repetir el cierre recupera su comprobante.",
            HelpdeskContractExamples.Video with { Completed = true });
        const string issue = "Revalida el pedido y entrega una cookie HttpOnly de hasta cinco minutos, solo para esta captura y sesión.";
        Api(document, Organization + Playback, HttpMethod.Post, [Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll], issue, null);
        Api(document, Platform + Playback, HttpMethod.Post, [PlatformPermissions.Helpdesk.Read], issue, null);
        if (Contract.Find(document, Block, HttpMethod.Put) is { } upload)
            upload.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Content = new Dictionary<string, OpenApiMediaType> { ["application/octet-stream"] = Binary() },
            };
        var unavailable = ModuleError(409, HelpdeskRequestErrors.FilesUnavailableCode);
        Contract.AddErrors(document, Complete, HttpMethod.Post, [unavailable]);
        Contract.AddErrors(document, Videos, HttpMethod.Post, [unavailable, ModuleError(429, HelpdeskRequestErrors.HourlyLimitReachedCode)]);
        Contract.AddErrors(document, Block, HttpMethod.Put, [unavailable, ModuleError(413, HelpdeskRequestErrors.FileTooLargeCode),
            ModuleError(429, HelpdeskRequestErrors.UploadBusyCode), ModuleError(429, HelpdeskRequestErrors.UploadQueueFullCode)]);
    }
}
