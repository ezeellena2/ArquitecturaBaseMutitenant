using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Alta común de catálogos manuales o nacidos de una propuesta, dentro de la transacción del servicio.</summary>
internal sealed class FormCatalogCreator(IFormCatalogRepository repository, FormCatalogFieldEditor fieldEditor,
    FormCatalogItemEditor editor, FormCatalogFiltersPolicy filters)
{
    /// <summary>
    /// Bloqueos, lecturas, reglas y escrituras, en ese orden: las fuentes de los campos se bloquean antes de leerlas, y los filtros
    /// se deciden contra su fuente dentro de la transacción. Los campos nacen sin valores.
    /// </summary>
    public async Task<Result<(FormCatalog Catalog, IReadOnlyList<FormCatalogItemIdentity> Identities)>> CreateAsync(
        CreateFormCatalogRequest request, FormCatalogProposal? origin, CancellationToken ct)
    {
        var sources = FormCatalogFieldEditor.SourcesOf(request.Fields);
        if (sources.Count > 0) await repository.LockAsync(sources, ct);
        return await PrepareAsync(request, origin, persist: true, ct);
    }

    /// <summary>Valida el alta completa en un agregado transitorio, sin guardar sus opciones ni sus campos.</summary>
    public Task<Result<(FormCatalog Catalog, IReadOnlyList<FormCatalogItemIdentity> Identities)>> PreviewAsync(
        CreateFormCatalogRequest request, CancellationToken ct) => PrepareAsync(request, null, persist: false, ct);

    private async Task<Result<(FormCatalog Catalog, IReadOnlyList<FormCatalogItemIdentity> Identities)>> PrepareAsync(
        CreateFormCatalogRequest request, FormCatalogProposal? origin, bool persist, CancellationToken ct)
    {
        var catalog = await NewCatalogAsync(request, origin, ct);
        if (catalog.IsFailure) return catalog.Error;
        var changes = FormCatalogItemChanges.Of(request);
        var fields = await fieldEditor.ChangeAsync(catalog.Value, request.Fields, request.Presentation, changes, [], ct);
        if (fields.IsFailure) return fields.Error;
        var applied = changes.Items.Count == 0 ? Result.Success<IReadOnlyList<FormCatalogItemIdentity>>([])
            : await editor.ApplyAsync(catalog.Value, changes, fields.Value.ConvertedFields, ct, addItems: persist);
        if (applied.IsFailure) return applied.Error;
        // Un rechazo desde WhatsApp se contesta en la misma UoW que recibió el mensaje. No se agrega un catálogo a medias.
        if (persist) repository.Add(catalog.Value);
        return (catalog.Value, applied.Value);
    }

    /// <summary>
    /// El catálogo del alta, con el origen y el tipo que ya no cambian. Uno a mano no lleva filtros; uno de miembros o de contactos
    /// es siempre de texto, no lleva opciones (<see cref="FormCatalogErrors.WrongSource"/>) y sus filtros se validan contra su fuente.
    /// </summary>
    private async Task<Result<FormCatalog>> NewCatalogAsync(CreateFormCatalogRequest request, FormCatalogProposal? origin, CancellationToken ct)
    {
        var source = request.Source!.Value;
        if (source == FormCatalogSource.Manual)
        {
            if (request.Filters is not null) return FormCatalogErrors.WrongSource;
            return FormCatalog.CreateManual(request.Name!, request.Description, request.ValueType ?? FormCatalogValueType.Text, origin);
        }

        if (request.Items is { Count: > 0 } || request.ValueType is not (null or FormCatalogValueType.Text)) return FormCatalogErrors.WrongSource;
        var decided = await filters.DecideAsync(source, request.Filters!,
            FormCatalogFiltersPolicy.SampleOf(source, request.SampleMemberId, request.SampleContactId), ct);
        if (decided.IsFailure) return decided.Error;
        return source == FormCatalogSource.Members
            ? FormCatalog.CreateMembers(request.Name!, request.Description, decided.Value, origin)
            : FormCatalog.CreateContacts(request.Name!, request.Description, decided.Value, origin);
    }
}
