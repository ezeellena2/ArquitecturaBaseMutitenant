using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Guarda los valores de una persona por delta (E16, B4) dentro de la transacción del servicio: bloqueos, lecturas, reglas y
/// escrituras, en ese orden. Los bloqueos son los de la precisión 6 (los datos que nombra el cambio, la persona y las fuentes), así
/// dos guardados de la misma persona van de a uno y nadie carga un valor mientras su dato cambia. Un dato ausente se conserva,
/// <c>null</c> lo limpia, un texto tiene hasta <see cref="FormsTextLimits.PersonDataText"/> y una opción tiene que ser una activa de
/// la fuente del dato; la que ya tenía se conserva aunque esté dada de baja, como el valor de un campo de la E13
/// (<see cref="FormCatalogFieldOptionPolicy"/>). La versión se compara siempre, también sin cambios, y sin cambios la fila no se
/// escribe ni se audita (concurrencia).
/// </summary>
internal sealed class FormPersonDataValueEditor(IFormPersonDataRepository repository, IFormPersonDataReader reader,
    IFormCatalogReader catalogs, IDurableIdempotencyWriter idempotency)
{
    /// <summary>
    /// Aplica el cambio con la versión leída: <c>null</c> si la persona todavía no tenía fila, y entonces la crea si el cambio guarda
    /// algún valor (sin valores no se escribe nada, y la versión que vuelve es la de una fila sin guardar). Una persona que no
    /// es de la organización es <see cref="FormPersonDataErrors.MemberNotFound"/>; un valor que no sirve,
    /// <see cref="FormPersonDataErrors.ValueInvalid"/> en cada dato.
    /// </summary>
    public async Task<Result<FormPersonDataValues>> SaveAsync(UpdateMemberPersonDataRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var delta = request.Values ?? throw new ArgumentException("The values are required.", nameof(request));
        await repository.LockForValuesAsync([.. delta.Keys], request.MemberId, ct);
        if (!await reader.IsMemberAsync(request.MemberId, ct)) return FormPersonDataErrors.MemberNotFound;

        var definitions = (await repository.ListAllAsync(ct)).ToDictionary(data => data.Id);
        await repository.LockSourcesAsync(SourcesOf(delta, definitions), ct);
        var row = await repository.GetValuesAsync(request.MemberId, request.Version, ct);
        if (row is null ? request.Version is not null : row.Version != request.Version)
            throw new ConcurrencyConflictException("The person's values changed since they were read.");

        var normalized = await NormalizeAsync(delta, definitions, row?.ReadValues() ?? new Dictionary<Guid, string>(), ct);
        if (normalized.IsFailure) return normalized.Error;
        idempotency.BindReceipt(FormPersonDataReceipts.Values, request.MemberId);
        if (row is not null)
        {
            row.Apply(normalized.Value);
            return row;
        }

        // Sin fila, una nueva se agrega solo si guarda algún valor: limpiar lo que no tiene no escribe ni audita una fila vacía.
        var created = FormPersonDataValues.Create(request.MemberId);
        if (created.Apply(normalized.Value)) repository.AddValues(created);
        return created;
    }

    /// <summary>
    /// Cada valor del cambio, limpio como un texto que entra a la API: un texto en blanco limpia, como <c>null</c>, y una opción va
    /// por su identidad canónica. El dato tiene que ser uno activo de la organización; las opciones nuevas se leen de una vez por fuente.
    /// </summary>
    private async Task<Result<IReadOnlyDictionary<Guid, string?>>> NormalizeAsync(IReadOnlyDictionary<Guid, string?> delta,
        Dictionary<Guid, FormPersonDataDefinition> definitions, IReadOnlyDictionary<Guid, string> stored, CancellationToken ct)
    {
        var normalized = new Dictionary<Guid, string?>();
        var invalid = new List<Guid>();
        var options = new List<(Guid DataId, Guid CatalogId, Guid OptionId)>();
        foreach (var (dataId, raw) in delta)
        {
            if (!definitions.TryGetValue(dataId, out var data) || !data.IsActive)
            {
                invalid.Add(dataId);
                continue;
            }

            var value = TextNormalizer.Clean(raw);
            if (value is null)
            {
                normalized[dataId] = null;
            }
            else if (data.Type == FormPersonDataType.Text)
            {
                if (value.Length > FormsTextLimits.PersonDataText) invalid.Add(dataId);
                else normalized[dataId] = value;
            }
            else if (Guid.TryParse(value, out var optionId) && data.CatalogId is { } catalogId)
            {
                var option = optionId.ToString("D");
                normalized[dataId] = option;
                if (!string.Equals(stored.GetValueOrDefault(dataId), option, StringComparison.Ordinal))
                    options.Add((dataId, catalogId, optionId));
            }
            else
            {
                invalid.Add(dataId);
            }
        }

        foreach (var source in options.GroupBy(option => option.CatalogId))
        {
            var found = await catalogs.ListOptionsByIdsAsync(source.Key, [.. source.Select(option => option.OptionId).Distinct()], ct);
            var active = found.Where(option => option.IsActive).Select(option => option.Id).ToHashSet();
            invalid.AddRange(source.Where(option => !active.Contains(option.OptionId)).Select(option => option.DataId));
        }

        return invalid.Count == 0 ? normalized : Invalid(invalid);
    }

    // Las fuentes de los datos de catálogo activos que reciben un valor: sus opciones se eligen bajo el bloqueo de su catálogo.
    private static Guid[] SourcesOf(IReadOnlyDictionary<Guid, string?> delta, Dictionary<Guid, FormPersonDataDefinition> definitions) =>
        [.. delta.Where(pair => pair.Value is not null)
            .Select(pair => definitions.GetValueOrDefault(pair.Key))
            .Where(data => data is { IsActive: true, Type: FormPersonDataType.Catalog, CatalogId: not null })
            .Select(data => data!.CatalogId!.Value)
            .Distinct()];

    // Un solo error con el campo de cada dato que no sirve, así la pestaña marca todos a la vez.
    private static ValidationError Invalid(List<Guid> personDataIds)
    {
        var errors = personDataIds.Distinct().Select(id => (ValidationError)FormPersonDataErrors.ValueInvalid(id)).ToArray();
        return new ValidationError(errors[0].Code, errors[0].Description,
            errors.SelectMany(error => error.Errors).ToDictionary(StringComparer.Ordinal), errors[0].Type);
    }
}
