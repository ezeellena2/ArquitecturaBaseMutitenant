using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Los catálogos de la organización (E12). Cada escritura valida afuera y usa una sola UoW: el alta, y guardar todo junto con la
/// versión del catálogo (C3), que toma su bloqueo, cambia solo las opciones que vienen y toca siempre la fila del catálogo, así
/// un guardado sin cambios compara la versión (409 común) sin tocar ni auditar opciones. Los filtros de uno de miembros o de
/// contactos se validan contra su fuente (<see cref="FormCatalogFiltersPolicy"/>). Desde la E13, uno a mano guarda también sus
/// campos, su presentación y los valores de sus opciones (<see cref="FormCatalogFieldEditor"/>), bajo el bloqueo del catálogo y de
/// las fuentes de sus campos; el armado de las respuestas de lectura, su estado «No se puede usar» y los avisos de WhatsApp viven
/// en <see cref="FormCatalogResponseBuilder"/>.
/// </summary>
internal sealed class FormCatalogService(IFormCatalogReader reader, IFormCatalogRepository repository, IDurableIdempotencyWriter idempotency,
    FormCatalogItemEditor editor, FormCatalogFieldEditor fieldEditor, FormCatalogFiltersPolicy filters, FormCatalogCreator creator,
    FormCatalogResponseBuilder responses, IRequestValidator validator, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<FormCatalogService> logger) : IFormCatalogService
{
    public Task<Result<PagedResult<FormCatalogRow>>> ListAsync(ListFormCatalogsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, clock, "ListFormCatalogs", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (request.FolderId is not null && request.WithoutFolder) return FormFolderErrors.InvalidFilter;
            var sort = SortDescriptor.Parse(request.Sort);
            var canReadForms = await responses.CanReadFormsAsync(cancellationToken);
            var effectiveRequest = !canReadForms && string.Equals(sort?.Field, "usedByCount", StringComparison.OrdinalIgnoreCase)
                ? request with { Sort = null }
                : request;
            var needsChannel = string.Equals(sort?.Field, "status", StringComparison.OrdinalIgnoreCase)
                && request.Source is not (FormCatalogSourceFilter.Manual or FormCatalogSourceFilter.Members)
                && request.Status != FormCatalogStatusFilter.Inactive;
            bool? contactsChannelAvailable = needsChannel
                ? await filters.IsContactsChannelAvailableAsync(cancellationToken)
                : null;
            var page = await reader.ListAsync(effectiveRequest, contactsChannelAvailable ?? true, cancellationToken);
            return Result.Success(page.WithItems(await responses.RowsAsync(page.Items, contactsChannelAvailable, canReadForms, cancellationToken)));
        });
    }

    public Task<Result<FormCatalogFilterCountsResponse>> GetFilterCountsAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "GetFormCatalogFilterCounts",
            async () => Result.Success(await reader.CountFiltersAsync(cancellationToken)));

    public Task<Result<FormCatalogResponse>> GetAsync(Guid catalogId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<FormCatalogResponse>(logger, clock, "GetFormCatalog", async () =>
        {
            var catalog = await reader.FindAsync(catalogId, cancellationToken);
            if (catalog is null) return FormCatalogErrors.NotFound;
            return await responses.DetailAsync(catalog, cancellationToken);
        });

    public Task<Result<PagedResult<FormCatalogItemRow>>> ListItemsAsync(Guid catalogId, ListFormCatalogItemsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormCatalogItemRow>>(logger, clock, "ListFormCatalogItems", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (await reader.FindAsync(catalogId, cancellationToken) is not { } catalog) return FormCatalogErrors.NotFound;
            return await responses.ItemsWithIssuesAsync(catalog, await reader.ListItemsAsync(catalogId, request, cancellationToken),
                cancellationToken);
        });
    }

    public Task<Result<PagedResult<FormCatalogUsedByRow>>> ListUsedByAsync(Guid catalogId, CatalogUsedByRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormCatalogUsedByRow>>(logger, clock, "ListFormCatalogUsedBy", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await responses.ListUsedByAsync(catalogId, request, cancellationToken);
        });
    }

    public Task<Result<FormCatalogCreatedResponse>> CreateAsync(CreateFormCatalogRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormCatalogCreatedResponse>(logger, clock, "CreateFormCatalog", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var saved = await unitOfWork.ExecuteInTransactionAsync(ct => creator.CreateAsync(request, origin: null, ct), CommitPolicy.OnSuccess,
                cancellationToken);
            if (saved.IsFailure) return saved.Error;
            var (catalog, identities) = saved.Value;
            // La versión es la que trajo el INSERT, nunca la de una relectura (concurrencia.md).
            var summary = await reader.FindAsync(catalog.Id, cancellationToken)
                ?? throw new InvalidOperationException("The catalog that was just created can't be read.");
            return new FormCatalogCreatedResponse(await responses.DetailAsync(summary with { Version = catalog.Version }, cancellationToken),
                identities);
        });
    }

    public Task<Result<FormCatalogUpdatedResponse>> UpdateAsync(UpdateFormCatalogRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormCatalogUpdatedResponse>(logger, clock, "UpdateFormCatalog", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var saved = await unitOfWork.ExecuteInTransactionAsync(ct => UpdateCoreAsync(request, ct), CommitPolicy.OnSuccess,
                cancellationToken);
            if (saved.IsFailure) return saved.Error;
            return new FormCatalogUpdatedResponse(saved.Value.Catalog.Version, saved.Value.Identities, saved.Value.FieldIdentities);
        });
    }

    public Task<Result<FormCatalogUpdatedResponse>> ApproveAsync(Guid catalogId, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<FormCatalogUpdatedResponse>(logger, clock, "ApproveFormCatalog", async () =>
        {
            var saved = await unitOfWork.ExecuteInTransactionAsync(async inner =>
            {
                var pending = await GetPendingForWriteAsync(catalogId, version, inner);
                if (pending.IsFailure) return Result.Failure<FormCatalog>(pending.Error);
                var catalog = pending.Value;
                if (catalog.ReadFilters() is { } stored)
                {
                    var checkedFilters = await filters.RevalidateAsync(catalog.Source, stored, inner);
                    if (checkedFilters.IsFailure) return Result.Failure<FormCatalog>(checkedFilters.Error);
                }

                var approved = catalog.Approve();
                if (approved.IsFailure) return Result.Failure<FormCatalog>(approved.Error);
                repository.MarkUpdated(catalog);
                return Result.Success(catalog);
            }, CommitPolicy.OnSuccess, ct);
            return saved.IsFailure ? saved.Error : new FormCatalogUpdatedResponse(saved.Value.Version, [], []);
        });

    public Task<Result> DiscardProposalAsync(DiscardFormCatalogProposalRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, clock, "DiscardFormCatalogProposal", () =>
            unitOfWork.ExecuteInTransactionAsync(async inner =>
            {
                var pending = await GetPendingForWriteAsync(request.CatalogId, request.Version, inner);
                if (pending.IsFailure) return Result.Failure(pending.Error);
                var allowed = pending.Value.DiscardProposal();
                if (allowed.IsFailure) return allowed;
                repository.Remove(pending.Value);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));
    }

    private async Task<Result<FormCatalog>> GetPendingForWriteAsync(Guid catalogId, uint version, CancellationToken ct)
    {
        await repository.LockAsync([catalogId], ct);
        var catalog = await repository.GetByIdAsync(catalogId, version, ct);
        if (catalog is null) return FormCatalogErrors.NotFound;
        if (catalog.Version != version) throw new ConcurrencyConflictException("The catalog changed since it was read.");
        return catalog.IsPendingProposal ? catalog : FormCatalogErrors.NotProposed;
    }

    /// <summary>
    /// Bloqueo, lecturas, reglas y escrituras, en ese orden. «Dar de baja» y «Reactivar» mandan el mismo guardado con lo pendiente:
    /// reactivar va antes de cambiar opciones y dar de baja, después, así un catálogo que sigue de baja no cambia sus opciones. Los
    /// campos y la presentación van antes de las opciones, que guardan los valores de los campos activos de este guardado; un campo
    /// que cambia de tipo o de regla convierte y comprueba antes los valores guardados de todas las opciones. Desde la E13, uno que es
    /// fuente de campos activos de otros catálogos no se da de baja, quitar un campo con valores se confirma y una opción que es valor
    /// de otra no se borra (<see cref="FormCatalogFieldEditor"/>).
    /// </summary>
    private async Task<Result<(FormCatalog Catalog, IReadOnlyList<FormCatalogItemIdentity> Identities,
        IReadOnlyList<FormCatalogFieldIdentity> FieldIdentities)>> UpdateCoreAsync(UpdateFormCatalogRequest request, CancellationToken ct)
    {
        await repository.LockWithSourcesAsync(request.CatalogId, FormCatalogFieldEditor.SourcesOf(request.Fields), ct,
            deletingItems: request.DeleteItems is { Count: > 0 });
        var catalog = await repository.GetByIdAsync(request.CatalogId, request.Version!.Value, ct);
        if (catalog is null) return FormCatalogErrors.NotFound;
        // Con una versión vieja, el 409 común antes de cualquier regla de las opciones: la pantalla abre el conflicto (concurrencia.md).
        if (catalog.Version != request.Version) throw new ConcurrencyConflictException("The catalog changed since it was read.");
        if (request.IsActive!.Value)
        {
            var active = catalog.Reactivate();
            if (active.IsFailure) return active.Error;
        }
        else
        {
            // Dar de baja una fuente de campos activos es un error que se corrige, no un conflicto (lección 2).
            var deactivable = await fieldEditor.CheckDeactivationAsync(catalog, ct);
            if (deactivable.IsFailure) return deactivable.Error;
        }

        catalog.Rename(request.Name!, request.Description);
        var changes = FormCatalogItemChanges.Of(request);
        var fields = await fieldEditor.ChangeAsync(catalog, request.Fields, request.Presentation, changes,
            request.ConfirmedFieldRemovals ?? [], ct);
        if (fields.IsFailure) return fields.Error;

        IReadOnlyList<FormCatalogItemIdentity> identities = [];
        if (request.ChangesItems)
        {
            var applied = await editor.ApplyAsync(catalog, changes, fields.Value.ConvertedFields, ct);
            if (applied.IsFailure) return applied.Error;
            identities = applied.Value;
        }

        if (request.Filters is not null)
        {
            if (catalog.Source == FormCatalogSource.Manual) return FormCatalogErrors.WrongSource;
            var decided = await filters.DecideAsync(catalog.Source, request.Filters,
                FormCatalogFiltersPolicy.SampleOf(catalog.Source, request.SampleMemberId, request.SampleContactId),
                catalog.ReadFilters()?.SampleId, ct);
            if (decided.IsFailure) return decided.Error;
            var changed = catalog.ChangeFilters(decided.Value);
            if (changed.IsFailure) return changed.Error;
        }

        if (!request.IsActive.Value) catalog.Deactivate();
        repository.MarkUpdated(catalog);
        idempotency.BindReceipt(FormEditReceipts.Options, catalog.Id);
        return (catalog, identities, fields.Value.Identities);
    }

}
