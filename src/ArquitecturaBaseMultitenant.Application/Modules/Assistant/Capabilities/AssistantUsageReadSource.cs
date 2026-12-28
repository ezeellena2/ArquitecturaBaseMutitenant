using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;

/// <summary>Las lecturas del uso del Asistente en Organización y en Plataforma (ADR 0074), con el mismo <see cref="IAssistantUsageService"/> de sus pantallas.</summary>
internal sealed class AssistantUsageReadSource(IAssistantUsageService usage) : IReadCapabilitySource
{
    internal const string Usage = "platform_assistant_usage";
    internal const string OrganizationUsage = "org_assistant_usage";

    public ResourceManager Texts => AssistantTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Usage, 1, Access.Platform, [PlatformPermissions.Assistant.Read], null,
            [new("month", "month", true), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/assistant/usage"],
            Screen = "platform.assistant.usage",
        },
        new(OrganizationUsage, 1, Access.Business, [Permissions.Assistant.Configure], "assistant",
            [
                new("month", "month", true),
                new("groupBy", "string", Values: Enum.GetNames<AssistantUsageGrouping>()),
                CapabilityParameter.Page,
                CapabilityParameter.PageSize,
            ])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/organization/assistant/usage"],
            Screen = "business.assistant.usage",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        var result = capability.Key switch
        {
            Usage => await usage.ListPlatformAsync(
                new PlatformAssistantUsageRequest(arguments.Text("month"), arguments.Page, arguments.PageSize), cancellationToken),
            OrganizationUsage => await usage.ListOrganizationAsync(
                new OrganizationAssistantUsageRequest(arguments.Text("month"), arguments.EnumValue<AssistantUsageGrouping>("groupBy"),
                    arguments.Page, arguments.PageSize), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not an assistant usage capability."),
        };
        return result.IsFailure ? result.Error : CapabilityValue.Of(result.Value, Project(result.Value));
    }

    private static CapabilityAssistantProjection Project(AssistantUsagePageResponse page)
    {
        var rows = page.Rows.Items.Take(CapabilityLimits.PageRows).ToArray();
        var subjects = rows
            .Where(row => row.NamesPerson && row.PersonId is { } personId && personId != Guid.Empty)
            .Select(row => CapabilitySubject.Account(row.PersonId!.Value, row.DisplayName))
            .ToArray();
        return new CapabilityAssistantProjection(new
        {
            page.Month,
            page.Cost,
            page.PlatformKeyCost,
            page.Budget,
            page.TotalQueries,
            page.PeopleCount,
            page.OrganizationCount,
            page.BudgetProgress,
            Items = rows.Select(row => new
            {
                Kind = row.Kind.ToString(),
                row.OrganizationId,
                row.PersonId,
                row.Day,
                row.DisplayName,
                row.Queries,
                row.Cost,
                row.DailyLimit,
                row.MonthlyBudget,
                row.PeopleCount,
                FundingMode = row.FundingMode?.ToString(),
                row.BudgetProgress,
            }).ToArray(),
            page.Rows.TotalCount,
            page.Rows.HasNext,
            Partial = false,
        }, subjects);
    }
}
