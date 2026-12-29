using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Administración de WhatsApp de la organización activa, sin mensajes, nombres de integrantes ni contenido de los asistentes.</summary>
internal sealed class WhatsAppReadSource(IConversationAgentReader agents, IWhatsAppAgentDirectoryService directory,
    IOrganizationWhatsAppTeamService teams, IWhatsAppAttentionService attention, IWhatsAppSettingsService settings, ITenantContext tenant)
    : IReadCapabilitySource
{
    internal const string Assistants = "org_whatsapp_assistants";
    private const string Teams = "org_whatsapp_teams";
    private const string Attention = "org_whatsapp_attention";
    private const string Settings = "org_whatsapp_settings";

    public ResourceManager Texts => WhatsAppTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Assistants, 1, Access.Business, [Permissions.WhatsApp.Manage], WhatsAppFeature.Key,
            [new("assistantId", "uuid"), new("status", "string", Values: Enum.GetNames<ConversationAgentStatus>()), .. ListParameters])
        {
            Exposure = CapabilityExposure.Organization,
            AlsoRequires = ["assistant"],
            Routes = ["GET api/organization/whatsapp/assistant/agents", "GET api/organization/whatsapp/assistant/agents/{id}"],
            Screen = "business.whatsapp.assistants",
            ExternalText = ["items[].name", "name"],
        },
        new(Teams, 1, Access.Business, [Permissions.WhatsApp.Manage], WhatsAppFeature.Key,
            [new("teamId", "uuid"), .. ListParameters])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/organization/whatsapp/teams", "GET api/organization/whatsapp/teams/{id}"],
            Screen = "business.whatsapp.teams",
            ExternalText = ["items[].name", "name"],
        },
        new(Attention, 1, Access.Business, [Permissions.WhatsApp.Manage], WhatsAppFeature.Key, [])
        {
            Exposure = CapabilityExposure.Organization,
            AlsoRequires = ["assistant"],
            Routes = ["GET api/organization/whatsapp/attention"],
            Screen = "business.whatsapp.assistant",
        },
        new(Settings, 1, Access.Business, [Permissions.Settings.Read], WhatsAppFeature.Key, [])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/organization/whatsapp/settings"],
            Screen = "business.whatsapp.settings",
        },
    ];

    // Con identificador se abre una ficha. Sin él se usa la página acotada de CapabilityArguments.
    private static CapabilityParameter[] ListParameters =>
        [new("search", "string"), CapabilityParameter.Page with { Required = false }, CapabilityParameter.PageSize with { Required = false }];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        return capability.Key switch
        {
            Assistants => await AssistantsAsync(arguments, ct),
            Teams => await TeamsAsync(arguments, ct),
            Attention => await AttentionAsync(ct),
            Settings => await SettingsAsync(ct),
            _ => throw new ArgumentOutOfRangeException(nameof(capability)),
        };
    }

    private async Task<Result<CapabilityData>> AssistantsAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        if (arguments.Id("assistantId") is { } id)
        {
            var detail = await directory.GetAsync(id, ct);
            if (detail.IsFailure) return detail.Error;
            var row = detail.Value;
            // Editar compara también el conocimiento compartido. La baja solo compara la versión del asistente.
            return CapabilityValue.Of(new
            {
                row.Id,
                row.Name,
                row.IsPrimary,
                row.IsActive,
                Version = WhatsAppConfigurationActionPolicy.LaterVersion(row.Version, row.KnowledgeVersion ?? 0),
                RemovalVersion = row.Version,
            }, new(new { row.Id, row.Name, row.IsPrimary, row.IsActive }, []));
        }

        // El directorio de la pantalla crea el principal si falta. En solo lectura usamos su misma consulta sin esa escritura.
        var list = await agents.ListAsync(new ConversationAgentListRequest
        {
            Page = arguments.Page,
            PageSize = arguments.PageSize,
            Search = arguments.Text("search"),
            Status = arguments.EnumValue<ConversationAgentStatus>("status") ?? ConversationAgentStatus.All,
        }, ct);
        return list.IsFailure ? list.Error : Page(list.Value.Map(row => new { row.Id, row.Name, row.IsPrimary, row.IsActive }));
    }

    private async Task<Result<CapabilityData>> TeamsAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        if (arguments.Id("teamId") is { } id)
        {
            var detail = await teams.GetAsync(id, ct);
            if (detail.IsFailure) return detail.Error;
            var row = detail.Value;
            var team = new { row.Id, row.Name, Inbox = row.Inbox.ToString(), MemberCount = row.Members.Count, row.NotifyAfterMinutes, row.Version };
            return CapabilityValue.Of(team, new(team, []));
        }

        var list = await teams.ListAsync(new WhatsAppTeamListRequest
        {
            Page = arguments.Page,
            PageSize = arguments.PageSize,
            Search = arguments.Text("search"),
        }, ct);
        return list.IsFailure ? list.Error : Page(list.Value.Map(row => new
        {
            row.Id,
            row.Name,
            Inbox = row.Inbox.ToString(),
            row.MemberCount,
            row.NotifyAfterMinutes,
            row.Version,
        }));
    }

    private static CapabilityValue<PagedResult<T>> Page<T>(PagedResult<T> result)
    {
        var page = result.WithItems([.. result.Items.Take(CapabilityLimits.PageRows)]);
        return CapabilityValue.Of(page, new(new { page.Items, page.TotalCount, page.HasNext, Partial = false }, []));
    }

    private async Task<Result<CapabilityData>> AttentionAsync(CancellationToken ct)
    {
        if (tenant.TenantKind != TenantKind.Business || tenant.TenantId is not { } id) return TenantErrors.NotFound;
        var result = await attention.GetAsync(ct);
        if (result.IsFailure) return result.Error;
        var row = result.Value;
        var version = WhatsAppConfigurationActionPolicy.LaterVersion(row.Customers.Version, row.Internal.Version);
        return CapabilityValue.Of(new { Id = id, Version = version, row.Customers, row.Internal },
            new(new { Customers = Inbox(row.Customers), Internal = Inbox(row.Internal) }, []));

        static object Inbox(WhatsAppInboxAttentionSettings inbox) =>
            new { Mode = inbox.Mode.ToString(), ReturnRule = inbox.ReturnRule.ToString(), inbox.IdleMinutes };
    }

    private async Task<Result<CapabilityData>> SettingsAsync(CancellationToken ct)
    {
        var result = await settings.GetAsync(ct);
        if (result.IsFailure) return result.Error;
        var row = result.Value;
        return CapabilityValue.Of(row, new(new
        {
            row.ChatRetentionDays,
            row.MaxOrganizationChatRetentionDays,
            row.FlowSessionHours,
            row.MaxFlowSessionHours,
        }, []));
    }
}
