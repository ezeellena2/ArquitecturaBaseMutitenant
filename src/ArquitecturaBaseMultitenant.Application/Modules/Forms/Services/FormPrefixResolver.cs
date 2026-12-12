using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Propone un prefijo libre desde el nombre del formulario en el alta sin <c>prefix</c>, o desde el del original al copiarlo (E17), y
/// comprueba formato, bloqueo y unicidad al crear, copiar o cambiar el prefijo de un borrador (E14, §4 y §6).
/// </summary>
internal sealed class FormPrefixResolver(IFormReader reader)
{
    public async Task<Result<string>> ResolveForCreateAsync(string? name, string? requestedPrefix, CancellationToken ct)
    {
        if (requestedPrefix is not null)
        {
            if (!FormDefinition.IsValidPrefix(requestedPrefix)) return FormDefinitionErrors.PrefixInvalid;
            if (await reader.PrefixExistsAsync(requestedPrefix, excludedFormId: null, ct)) return FormDefinitionErrors.PrefixTaken;
            return requestedPrefix;
        }

        var taken = await reader.ListPrefixesAsync(ct);
        return FormDefinition.SuggestPrefix(name, taken);
    }

    /// <summary>El prefijo para la copia (E17): el primero libre desde el del original, contando los borrados, que siguen reservados.</summary>
    public async Task<string> ProposeCopyAsync(string originalPrefix, CancellationToken ct) =>
        FormDefinition.SuggestCopyPrefix(originalPrefix, await reader.ListPrefixesAsync(ct));

    internal async Task<string> ProposeTemplateAsync(string preferred, CancellationToken ct)
    {
        var taken = await reader.ListPrefixesAsync(ct);
        return taken.Contains(preferred) ? FormDefinition.SuggestCopyPrefix(preferred, taken) : preferred;
    }

    public async Task<Result> ValidateChangeAsync(FormDefinition definition, string? requestedPrefix, bool isPrefixLocked,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (!FormDefinition.IsValidPrefix(requestedPrefix)) return FormDefinitionErrors.PrefixInvalid;
        if (isPrefixLocked && !string.Equals(definition.Prefix, requestedPrefix, StringComparison.Ordinal))
            return FormDefinitionErrors.PrefixLocked;
        if (!string.Equals(definition.Prefix, requestedPrefix, StringComparison.Ordinal)
            && await reader.PrefixExistsAsync(requestedPrefix!, definition.Id, ct))
        {
            return FormDefinitionErrors.PrefixTaken;
        }

        return Result.Success();
    }
}
