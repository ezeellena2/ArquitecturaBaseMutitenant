using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma la lista de formularios de quien diseña (E15, B10): con <c>formrecords.read</c>, con la cantidad y la última respuesta de
/// cada uno; sin ese permiso, como en la E14 (79). El ciclo de vida (E17, B12): los envíos abiertos de una publicada o dada de baja,
/// para el motivo de «Borrar», y el retiro de WhatsApp de una dada de baja, con una sola pregunta al canal por página.
/// </summary>
internal sealed class FormListBuilder(IFormReader reader, IPermissionService permissions, ICurrentUser user,
    FormRetirementBuilder retirement, IStructuredFormChannel formChannel)
{
    public async Task<PagedResult<FormSummaryResponse>> BuildAsync(ListFormsRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await CanReadRecordsAsync(ct)) return await WithChannelAsync(await reader.ListAsync(request, ct), ct);

        // Sin formrecords.read la lista sigue como en la E14 (79): sin la cantidad ni la última respuesta, y un orden por respuestas
        // vuelve al de siempre, como «Lo usan» en los catálogos, para que el orden tampoco deje ver los conteos.
        var effective = FormListSortFields.IsRecordSort(SortDescriptor.Parse(request.Sort)) ? request with { Sort = null } : request;
        var page = await reader.ListAsync(effective, ct);
        return await WithChannelAsync(page.Map(form => form with { RecordCount = null, LastRecord = null }), ct);
    }

    public async Task<PagedResult<FormOverviewResponse>> BuildOverviewAsync(ListFormOverviewRequest request, CancellationToken ct)
    {
        var page = await reader.ListOverviewAsync(request, ct);
        var connected = await HasConnectedNumberAsync(ct);
        return page.Map(form => form with { WhatsAppConnected = connected });
    }

    // Un borrador nunca se mandó: openSends queda null. El retiro, solo en una dada de baja; sin un Flow, null.
    private async Task<PagedResult<FormSummaryResponse>> WithChannelAsync(PagedResult<FormSummaryResponse> page, CancellationToken ct)
    {
        Guid[] published = [.. page.Items.Where(form => form.ActiveVersionNumber is not null).Select(form => form.Id)];
        var channel = await retirement.DescribeAsync(published, ct);
        var connected = await HasConnectedNumberAsync(ct);
        return page.Map(form =>
        {
            if (form.ActiveVersionNumber is null) return form with { WhatsAppConnected = connected };
            var state = channel.GetValueOrDefault(form.Id);
            return form with
            {
                OpenSends = state?.OpenSends ?? 0,
                Retirement = form.DeactivatedAtUtc is null ? null : state?.Retirement,
                WhatsAppConnected = connected,
            };
        });
    }

    private async Task<bool> HasConnectedNumberAsync(CancellationToken ct) =>
        formChannel.IsAvailable && await formChannel.HasConnectedNumberAsync(ct);

    private Task<bool> CanReadRecordsAsync(CancellationToken ct) => user.UserId is { } me
        ? permissions.HasPermissionAsync(me, Permissions.Forms.RecordsRead, ct)
        : Task.FromResult(false);
}
