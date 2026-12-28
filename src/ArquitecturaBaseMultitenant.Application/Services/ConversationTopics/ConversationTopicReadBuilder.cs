using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.ConversationTopics;

/// <summary>Temas por página, sin descripciones ni nombres de quienes los revisaron o descartaron.</summary>
internal sealed class ConversationTopicReadBuilder(IConversationTopicService topics, string key, string module, string permission,
    string route, string screen)
{
    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(key, 1, Access.Business, [permission], module,
            [CapabilityParameter.Page, CapabilityParameter.PageSize, new("search", "string"),
                new("status", "string", Values: Enum.GetNames<ConversationTopicFilter>())])
        {
            Exposure = CapabilityExposure.Organization,
            AlsoRequires = ["assistant"],
            Routes = ["GET " + route],
            Screen = screen,
            ExternalText = ["items[].topic"],
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key != Capabilities[0].Key)
            throw Invariant.Broken("La consulta no pertenece a esta fuente de temas de conversación.");
        var result = await topics.ListAsync(new ConversationTopicListRequest
        {
            Page = arguments.Page,
            PageSize = arguments.PageSize,
            Search = arguments.Text("search"),
            Status = arguments.Text("status"),
        }, ct);
        if (result.IsFailure) return result.Error;

        var page = result.Value.Map(row => new { row.Id, row.Topic, row.Questions, row.People, row.LastAtUtc, row.State, row.Version });
        return CapabilityValue.Of(page, new(new
        {
            Items = page.Items.Take(CapabilityLimits.PageRows).ToArray(),
            page.TotalCount,
            page.HasNext,
            Partial = false,
        }, []));
    }
}
