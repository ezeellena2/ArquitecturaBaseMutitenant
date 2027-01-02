using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;

/// <summary>Una acción del registro con la fuente de su área, que lista, resuelve y valida sin guardar.</summary>
internal sealed record AssistantActionEntry(AssistantActionDefinition Action, IAssistantActionSource Source);

/// <summary>Una propuesta guardada vuelta a resolver: por qué ya no está disponible o lo que muestra la pantalla.</summary>
internal sealed record AssistantActionReviewOutcome(AssistantProposalUnavailableReason? Reason, AssistantActionDefinition? Action,
    AssistantActionReview? Review)
{
    internal string? Title { get; init; }
    internal string? Effect { get; init; }
}

/// <summary>
/// El registro de las acciones (ADR 0068 §6). Junta las fuentes de las áreas por DI y comprueba que cada id con versión sea
/// único. Filtra en cada llamada por acceso, canal, módulo prendido, requisito, calificación y modelo del turno, con una sola
/// lectura de los permisos por llamada. No nombra a ningún área: el núcleo tampoco lo nombra a él.
/// </summary>
internal sealed class AssistantActionCatalog
{
    private readonly IReadOnlyList<AssistantActionEntry> _entries;
    private readonly Dictionary<string, ResourceManager> _texts;
    private readonly AssistantActionQualifications _qualifications;
    private readonly ICurrentUser _user;
    private readonly IFeatureService _features;
    private readonly IPermissionService _permissions;
    private readonly IPlatformPermissionService _platform;
    private readonly IExecutionActorContext? _actors;

    public AssistantActionCatalog(IEnumerable<IAssistantActionSource> sources, AssistantActionQualifications qualifications,
        ICurrentUser user, IFeatureService features, IPermissionService permissions, IPlatformPermissionService platform,
        IExecutionActorContext? actors = null)
    {
        _entries = sources.SelectMany(source => source.Definitions.Select(action => new AssistantActionEntry(action, source))).ToArray();
        if (_entries.GroupBy(entry => entry.Action.Key, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } twice)
            throw new InvalidOperationException($"The action {twice.Key} is declared twice.");
        _texts = _entries.ToDictionary(entry => entry.Action.Key, entry => entry.Source.Texts, StringComparer.Ordinal);
        (_qualifications, _user, _features, _permissions, _platform, _actors) =
            (qualifications, user, features, permissions, platform, actors);
    }

    private CapabilityChannel CurrentChannel => _actors?.Actor?.Channel ?? CapabilityChannel.Assistant;

    /// <summary>
    /// Lo que se le ofrece a quien pide con el modelo del turno. Sin modelo todavía (al preparar el turno), lo calificado con
    /// algún modelo: el turno sella después solo lo calificado con el suyo (<see cref="Seal"/>).
    /// </summary>
    internal async Task<IReadOnlyList<AssistantActionDefinition>> ListAsync(string? providerModelId, CancellationToken ct)
    {
        if (_user.UserId is not { } userId || _user.Access is not { } access) return [];
        var channel = CurrentChannel;
        var candidates = _entries.Select(entry => entry.Action)
            .Where(action => IsOfAccess(action.Requirement.Kind, access)
                && action.Exposure.Allows(channel, access)
                && (providerModelId is null ? _qualifications.IsOffered(action) : _qualifications.IsQualified(action, providerModelId)))
            .ToArray();
        if (candidates.Length == 0) return [];
        var granted = access == Access.Business ? await _permissions.GetBusinessPermissionsAsync(userId, ct) : null;
        var offered = new List<AssistantActionDefinition>();
        foreach (var action in candidates)
            if (await ModulesEnabledAsync(action, ct)
                && await HoldsAsync(userId, action.Requirement, granted, null, ct)) offered.Add(action);
        return offered;
    }

    /// <summary>La acción declarada con esa clave, sin autorizar a nadie; null si esta versión ya no existe.</summary>
    internal AssistantActionDefinition? DefinitionOf(string key) =>
        _entries.SingleOrDefault(entry => string.Equals(entry.Action.Key, key, StringComparison.Ordinal))?.Action;

    /// <summary>Los recursos con los textos de una acción, los que declara su fuente: del núcleo o de su módulo (KAN-218).</summary>
    internal ResourceManager TextsOf(AssistantActionDefinition action) => _texts[action.Key];

    /// <summary>Lo que sella el turno: lo preparado que pasó la calificación con su modelo (0068 §6).</summary>
    internal IReadOnlyList<string> Seal(IEnumerable<AssistantActionDefinition> prepared, string providerModelId) =>
        prepared.Where(action => _qualifications.IsQualified(action, providerModelId)).Select(action => action.Key).ToArray();

    /// <summary>Lo sellado que se sigue ofreciendo ahora: cada llamada vuelve a autorizar.</summary>
    internal async Task<IReadOnlyList<AssistantActionDefinition>> ListSealedAsync(IReadOnlyCollection<string> sealedKeys,
        string providerModelId, CancellationToken ct) =>
        sealedKeys.Count == 0 ? [] : (await ListAsync(providerModelId, ct)).Where(action => sealedKeys.Contains(action.Key, StringComparer.Ordinal)).ToArray();

    /// <summary>Una acción del sello que se sigue ofreciendo, con su fuente; null si está fuera del sello o ya no se ofrece.</summary>
    internal async Task<AssistantActionEntry?> FindAsync(string key, IReadOnlyCollection<string> sealedKeys, string providerModelId,
        CancellationToken ct)
    {
        if (!sealedKeys.Contains(key, StringComparer.Ordinal)) return null;
        var action = (await ListAsync(providerModelId, ct)).SingleOrDefault(value => string.Equals(value.Key, key, StringComparison.Ordinal));
        return action is null ? null : _entries.Single(entry => ReferenceEquals(entry.Action, action));
    }

    /// <summary>
    /// Una acción <c>Company</c>: el permiso se mira en la empresa de la acción, nunca «en alguna» (0068 §3). Sin empresa
    /// elegida solo alcanza el permiso de organización que la ruta también acepta.
    /// </summary>
    internal async Task<bool> HoldsInCompanyAsync(AssistantActionDefinition action, Guid? companyId, CancellationToken ct)
    {
        if (_user.UserId is not { } userId || _user.Access != Access.Business) return false;
        var granted = await _permissions.GetBusinessPermissionsAsync(userId, ct);
        if (companyId is null)
            return action.Requirement.OrganizationPermission is { } alternative && granted.Organization.Contains(alternative, StringComparer.Ordinal);
        return await HoldsAsync(userId, action.Requirement, granted, companyId, ct);
    }

    /// <summary>
    /// Vuelve a resolver una propuesta guardada para quien pide ahora (0068 §9): que su versión exista, su módulo siga
    /// prendido, quien pide tenga el requisito (en la empresa de la acción) y la fuente resuelva cada id, el destino y los
    /// <c>Record</c>. Corre en el alcance de solo lectura; la calificación no cuenta, porque es para ofrecerla al modelo.
    /// </summary>
    internal async Task<AssistantActionReviewOutcome> ReviewAsync(string key, Guid? targetId, uint? baseVersion,
        IReadOnlyList<AssistantActionResolvedValue> values, CancellationToken ct)
    {
        var entry = _entries.SingleOrDefault(item => string.Equals(item.Action.Key, key, StringComparison.Ordinal));
        if (entry is null || _user.UserId is not { } userId || _user.Access is not { } access
            || !IsOfAccess(entry.Action.Requirement.Kind, access)
            || !entry.Action.Exposure.Allows(CurrentChannel, access))
            return new(AssistantProposalUnavailableReason.Version, null, null);
        var action = entry.Action;
        if (!await ModulesEnabledAsync(action, ct)) return new(AssistantProposalUnavailableReason.Module, action, null);
        var granted = access == Access.Business ? await _permissions.GetBusinessPermissionsAsync(userId, ct) : null;
        var held = action.Requirement is { Kind: AssistantActionRequirementKind.Company, CompanyField: { } companyField }
            ? await HoldsInCompanyAsync(action, CompanyOf(values, companyField), ct)
            : await HoldsAsync(userId, action.Requirement, granted, null, ct);
        if (!held) return new(AssistantProposalUnavailableReason.Permission, action, null);
        var review = await entry.Source.ReviewAsync(new AssistantActionResolution(action, targetId, baseVersion, values), ct);
        if (review.IsSuccess) return Describe(entry.Source.Texts, action, review.Value);
        return new(review.Error.Type == Domain.Results.ErrorType.Forbidden ? AssistantProposalUnavailableReason.Permission
            : AssistantProposalUnavailableReason.Target, action, null);
    }

    private static AssistantActionReviewOutcome Describe(ResourceManager texts, AssistantActionDefinition action, AssistantActionReview review)
    {
        var culture = CultureInfo.CurrentUICulture;
        var values = review.Values.Select(value => value with
        {
            FieldName = value.FieldName ?? texts.GetString(ActionTexts.FieldKey(action, value.Field), culture),
        }).ToArray();
        return new(null, action, review with { Values = values })
        {
            Title = texts.GetString(ActionTexts.NameKey(action), culture),
            Effect = review.Effect ?? texts.GetString($"Action.{action.Key}.Effect", culture),
        };
    }

    private static Guid? CompanyOf(IReadOnlyList<AssistantActionResolvedValue> values, string field) =>
        values.SingleOrDefault(value => value.Field == field)?.Resolved is { ValueKind: System.Text.Json.JsonValueKind.String } id
            && Guid.TryParse(id.GetString(), out var parsed) ? parsed : null;

    internal static bool IsOfAccess(AssistantActionRequirementKind kind, Access access) => kind switch
    {
        AssistantActionRequirementKind.Consumer => access == Access.Consumer,
        AssistantActionRequirementKind.Self
            or AssistantActionRequirementKind.Organization
            or AssistantActionRequirementKind.Company => access == Access.Business,
        AssistantActionRequirementKind.Platform => access == Access.Platform,
        _ => false,
    };

    // La IA no tiene permisos propios: cuentan los efectivos de quien pide, con lo incluido (0068 §3, 260).
    /// <summary>Todos los módulos que pide la ruta que guarda, como su <c>[FeatureGate]</c>.</summary>
    private async Task<bool> ModulesEnabledAsync(AssistantActionDefinition action, CancellationToken ct)
    {
        foreach (var module in action.Modules)
            if (!await _features.IsEnabledAsync(module, ct)) return false;
        return true;
    }

    private async Task<bool> HoldsAsync(Guid userId, AssistantActionRequirement requirement, BusinessPermissions? granted,
        Guid? companyId, CancellationToken ct)
    {
        switch (requirement.Kind)
        {
            case AssistantActionRequirementKind.Consumer:
                return true;
            case AssistantActionRequirementKind.Self:
                return granted is not null;
            case AssistantActionRequirementKind.Platform:
                return requirement.Permission is { } platformPermission && await _platform.HasPermissionAsync(userId, platformPermission, ct);
            case AssistantActionRequirementKind.Organization:
                return granted is not null && requirement.Permission is { } permission && granted.Organization.Contains(permission, StringComparer.Ordinal);
            case AssistantActionRequirementKind.Company:
                if (granted is null || requirement.Permission is not { } companyPermission) return false;
                if (requirement.OrganizationPermission is { } alternative && granted.Organization.Contains(alternative, StringComparer.Ordinal)) return true;
                // Al listar no hay empresa todavía: se ofrece a quien lo tiene en alguna, y proponer lo mira en la elegida.
                return companyId is { } company
                    ? await _permissions.HasCompanyPermissionAsync(granted, company, companyPermission, ct)
                    : granted.Organization.Contains(companyPermission, StringComparer.Ordinal)
                        || granted.ByCompany.Values.Any(values => values.Contains(companyPermission, StringComparer.Ordinal));
            default:
                return false;
        }
    }
}
