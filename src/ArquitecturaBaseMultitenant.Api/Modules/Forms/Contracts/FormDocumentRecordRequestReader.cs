using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

internal static class FormDocumentRecordRequestReader
{
    internal static async Task<Result<FormDocumentRecordRequest>> ReadAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.HasFormContentType) return await ReadMultipartAsync(request, ct);
        if (!request.HasJsonContentType()) return RequestErrors.InvalidRequest;
        try
        {
            var payload = await request.ReadFromJsonAsync<RecordFormDocumentHttpRequest>(ct);
            return payload is null ? RequestErrors.InvalidRequest : new FormDocumentRecordRequest(payload.Version, payload.ConfirmRepeated == true, null, []);
        }
        catch (JsonException)
        {
            return RequestErrors.InvalidRequest;
        }
    }

    private static async Task<Result<FormDocumentRecordRequest>> ReadMultipartAsync(HttpRequest request, CancellationToken ct)
    {
        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(ct);
        }
        catch (InvalidDataException)
        {
            return RequestErrors.InvalidRequest;
        }
        var versions = form["version"];
        var repeats = form["confirmRepeated"];
        var answers = form["answers"];
        if (versions.Count != 1 || !uint.TryParse(versions[0], NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            || repeats.Count > 1 || answers.Count > 1) return RequestErrors.InvalidRequest;
        var repeated = false;
        if (repeats.Count == 1 && !bool.TryParse(repeats[0], out repeated)) return RequestErrors.InvalidRequest;
        return new FormDocumentRecordRequest(version, repeated, answers.Count == 1 ? answers[0] : null, form.Files.ToFileInputs());
    }
}
