using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Define los datos de las personas (E16) dentro de la transacción del servicio: bloqueos, lecturas, reglas y escrituras, en ese
/// orden. Los bloqueos son los de la precisión 6 (las definiciones de la organización, el dato y su fuente), así el tope de
/// <see cref="FormPersonDataDefinition.MaxActive"/> se cuenta de a una alta, la fuente no se da de baja en el medio y nadie carga un
/// valor mientras el dato cambia. Un dato que filtra una pregunta del borrador o de la versión activa de un formulario no cambia de
/// tipo ni de fuente, ni se da de baja (<see cref="FormPersonDataErrors.InUse"/>); cambiar el tipo o la fuente de uno con valores
/// pide confirmar cuántos, y los borra.
/// </summary>
internal sealed class FormPersonDataEditor(IFormPersonDataRepository repository, IFormPersonDataReader reader,
    IFormCatalogReader catalogs, IDurableIdempotencyWriter idempotency)
{
    /// <summary>El alta, al final de la organización; la fuente tiene que ser un catálogo a mano activo de la organización.</summary>
    public async Task<Result<FormPersonDataDefinition>> CreateAsync(CreateFormPersonDataRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var type = request.Type!.Value;
        var source = SourceOf(type, request.CatalogId);
        await repository.LockForDefinitionAsync(null, source, ct);
        var organization = await repository.ListAllAsync(ct);
        var created = FormPersonDataDefinition.Create(request.Name!, request.Key, type, request.CatalogId, organization);
        if (created.IsFailure) return created.Error;
        var usable = await CheckSourceAsync(source, ct);
        if (usable.IsFailure) return usable.Error;
        repository.Add(created.Value);
        idempotency.BindReceipt(FormPersonDataReceipts.Created, created.Value.Id);
        return created.Value;
    }

    /// <summary>
    /// Guarda el dato con la versión leída: una vieja es el 409 común antes de cualquier regla. Reactivar respeta el tope; el uso
    /// por un formulario frena cambiar el tipo o la fuente y darlo de baja, y nombra las preguntas solo a quien puede leer los
    /// formularios (<paramref name="canReadForms"/>). La fuente se comprueba si cambia o si el dato queda activo.
    /// </summary>
    public async Task<Result<FormPersonDataDefinition>> UpdateAsync(UpdateFormPersonDataRequest request, bool canReadForms,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var type = request.Type!.Value;
        var isActive = request.IsActive!.Value;
        var source = SourceOf(type, request.CatalogId);
        await repository.LockForDefinitionAsync(request.Id, source, ct);
        var data = await repository.GetByIdAsync(request.Id, request.Version!.Value, ct);
        if (data is null) return FormPersonDataErrors.NotFound;
        if (data.Version != request.Version) throw new ConcurrencyConflictException("The data item changed since it was read.");

        // Lecturas y reglas, sin tocar el dato: primero las del dominio, después el uso, la fuente y los valores que se borran.
        var organization = await repository.ListAllAsync(ct);
        var allowed = data.CheckUpdate(request.Name!, type, request.CatalogId, isActive, organization);
        if (allowed.IsFailure) return allowed.Error;

        var changesSource = data.ChangesSource(type, request.CatalogId);
        if (changesSource || (data.IsActive && !isActive))
        {
            var usages = await reader.ListUsagesAsync(data.Id, FormCatalogLimits.MaxFieldUsages, ct);
            if (usages.Count > 0) return FormPersonDataErrors.InUse(canReadForms ? [.. usages.Select(row => row.Usage)] : null);
        }

        if (changesSource || isActive)
        {
            var usable = await CheckSourceAsync(source, ct);
            if (usable.IsFailure) return usable.Error;
        }

        // Sin confirmación, cuántas personas tienen el dato frena con ese número exacto, leído bajo el bloqueo del dato que también
        // toma quien carga valores. Confirmado, se leen las filas que lo tienen con su bloqueo de fila: quien guarda otro dato de
        // esas personas en paralelo espera, y ninguna fila cambia entre leerla y escribirla.
        IReadOnlyList<FormPersonDataValues> withValue = [];
        if (changesSource && request.ConfirmValueRemoval == true) withValue = await repository.ListValuesWithAsync(data.Id, ct);
        else if (changesSource && await reader.CountValuesAsync(data.Id, ct) is > 0 and var count)
            return FormPersonDataErrors.ValueRemovalNotConfirmed(count);

        // Escrituras, con todas las reglas ya decididas: el dato y, si se confirmó, el valor de cada persona, que deja los demás.
        var updated = data.Update(request.Name!, type, request.CatalogId, isActive, organization);
        if (updated.IsFailure) return updated.Error;
        var cleared = new Dictionary<Guid, string?> { [data.Id] = null };
        foreach (var values in withValue) values.Apply(cleared);
        idempotency.BindReceipt(FormPersonDataReceipts.Edited, data.Id);
        return data;
    }

    // Solo un catálogo nombrado en uno de tipo catálogo se bloquea y se lee; lo demás (sin catálogo, o uno de texto con catálogo)
    // lo rechaza el dominio con SourceInvalid.
    private static Guid? SourceOf(FormPersonDataType type, Guid? catalogId) =>
        type == FormPersonDataType.Catalog && catalogId is { } id && id != Guid.Empty ? id : null;

    private async Task<Result> CheckSourceAsync(Guid? source, CancellationToken ct)
    {
        if (source is not { } catalogId) return Result.Success();
        var found = await catalogs.ListFieldSourcesAsync([catalogId], ct);
        return found is [{ Source: FormCatalogSource.Manual, IsActive: true }] ? Result.Success() : FormPersonDataErrors.SourceInvalid;
    }
}
