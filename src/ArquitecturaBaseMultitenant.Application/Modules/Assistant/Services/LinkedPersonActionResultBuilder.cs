using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Configuration.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Localization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Traduce el estado de una propuesta o el rechazo de su área a lo que el canal le contesta a la persona, sin decidir nada.</summary>
internal sealed class LinkedPersonActionResultBuilder(AssistantActionCatalog catalog, IEnumerable<IErrorTextSource> errors, IIdempotencyStore keys,
    IOptions<IdempotencyOptions> options, TimeProvider clock)
{
    internal AssistantActionDefinition? DefinitionOf(AssistantProposalBase proposal) => catalog.DefinitionOf(proposal.ActionKey);

    internal LinkedPersonActionResult Of(AssistantProposalBase proposal, LinkedPersonActionOutcome outcome)
    {
        var texts = catalog.DefinitionOf(proposal.ActionKey) is { } action ? catalog.TextsOf(action) : null;
        string? Text(string suffix) => texts?.GetString($"Action.{proposal.ActionKey}.{suffix}", CultureInfo.CurrentUICulture);
        return new(proposal.Id, proposal.ActionKey, outcome)
        {
            Title = Text("Name") ?? string.Empty,
            Message = outcome == LinkedPersonActionOutcome.Saved ? Text("Saved") : null,
        };
    }

    /// <summary>Null si se puede confirmar en el canal. Una propuesta vencida se distingue de una que cambió.</summary>
    internal LinkedPersonActionResult? Closed(AssistantProposalBase proposal, AssistantProposalResponse shown) => shown.State switch
    {
        AssistantProposalState.New => shown.ConfirmIn == "chat" ? null : Of(proposal, LinkedPersonActionOutcome.NeedsScreen),
        AssistantProposalState.Applied => Of(proposal, LinkedPersonActionOutcome.AlreadyDone),
        AssistantProposalState.Replaced => Of(proposal, LinkedPersonActionOutcome.Replaced),
        AssistantProposalState.Unconfirmed => Of(proposal, LinkedPersonActionOutcome.Unconfirmed),
        _ => Of(proposal, shown.UnavailableReason switch
        {
            AssistantProposalUnavailableReason.Permission => LinkedPersonActionOutcome.Forbidden,
            AssistantProposalUnavailableReason.Module => LinkedPersonActionOutcome.Off,
            _ when proposal.CreatedAtUtc.AddHours(options.Value.ValidityHours) <= clock.GetUtcNow().UtcDateTime => LinkedPersonActionOutcome.Expired,
            _ => LinkedPersonActionOutcome.Changed,
        }),
    };

    /// <summary>La propuesta sigue vigente y aun así el área no la guardó.</summary>
    internal LinkedPersonActionResult Rejected(AssistantProposalBase proposal, Error error)
    {
        if (error.Code == RequestErrors.ConcurrencyConflict.Code) return Of(proposal, LinkedPersonActionOutcome.Changed);
        // Sin escritor, o con una condición que apareció recién, el camino que queda es la pantalla.
        if (error.Code == CapabilityErrors.NotAvailableCode) return Of(proposal, LinkedPersonActionOutcome.NeedsScreen);
        var reason = error is ValidationError validation
            ? string.Join('\n', validation.Errors.SelectMany(field => field.Value).Select(message => TextOf(message) ?? message).Distinct(StringComparer.Ordinal))
            : TextOf(error.Code) ?? error.Description;
        return Of(proposal, LinkedPersonActionOutcome.Rejected) with { Message = reason };
    }

    /// <summary>El último intento empezó y todavía no dejó ni comprobante ni rechazo.</summary>
    internal async Task<bool> IsSavingAsync(AssistantProposalBase proposal, CancellationToken ct) =>
        proposal.ReadAttemptKeys() is [.., { } latest]
        && await keys.FindAsync((proposal as AssistantProposal)?.TenantId, proposal.OwnerUserId, latest.Key, ct) is { ResponseStatusCode: null };

    private string? TextOf(string code) => ErrorTexts.Find(code)
        ?? errors.Select(source => source.Find(code, CultureInfo.CurrentUICulture)).FirstOrDefault(text => text is not null);
}
