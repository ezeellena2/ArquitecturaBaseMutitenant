using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Adaptador de <see cref="IStructuredRecordSource"/> que resuelve por lote las tarjetas de respuestas capturadas para la conversación
/// (E14, §6.8, §7 y B10), omitiendo los valores cuando quien consulta no tiene <c>formrecords.read</c>.
/// </summary>
internal sealed class FormRecordSource(
    IFormReader formReader,
    IFormRecordCardFileReader fileReader,
    FormRecordCardBuilder cardBuilder,
    ICurrentUser currentUser,
    IPermissionService permissions,
    IFeatureService features) : IStructuredRecordSource
{
    public async Task<IReadOnlyList<StructuredRecordCard>> ReadAsync(
        IReadOnlyCollection<Guid> recordIds,
        string culture,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recordIds);
        if (recordIds.Count == 0)
        {
            return [];
        }

        var canReadValues = currentUser.Access == Access.Business && currentUser.UserId is { } viewerId
            && await permissions.HasPermissionAsync(viewerId, Permissions.Forms.RecordsRead, ct);
        var snapshots = await formReader.ListRecordsByIdsAsync(recordIds, ct);
        if (snapshots.Count == 0)
        {
            return [];
        }

        var cards = await cardBuilder.BuildCardsAsync(snapshots, canReadValues, culture, ct);
        if (!canReadValues)
        {
            return cards;
        }

        if (!await features.IsEnabledAsync("forms", ct))
        {
            return [.. cards.Select(card => card with
            {
                DefinitionId = null,
                Values = [.. card.Values!.Where(value => !StructuredAnswerRules.IsFileType(value.Type))],
            })];
        }

        Guid[] withFileQuestions =
        [
            .. cards.Where(card => card.Values!.Any(value => StructuredAnswerRules.IsFileType(value.Type)))
                .Select(card => card.RecordId),
        ];
        var files = await fileReader.ListCardFilesAsync(withFileQuestions, ct);
        var byQuestion = files.ToLookup(file => (file.RecordId, file.FieldId));
        return
        [
            .. cards.Select(card => card with
            {
                Files = [.. card.Values!.Where(value => StructuredAnswerRules.IsFileType(value.Type))
                    .SelectMany(value => byQuestion[(card.RecordId, value.FieldId)].OrderBy(file => file.Position))
                    .Select(file => file.ToResponse())],
            }),
        ];
    }
}
