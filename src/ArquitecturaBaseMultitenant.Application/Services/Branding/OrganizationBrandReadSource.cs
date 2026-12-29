using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>Lee la marca guardada o simula los cambios con la regla del editor. Ninguna de las dos consultas guarda.</summary>
internal sealed class OrganizationBrandReadSource(IOrganizationBrandService brands) : IReadCapabilitySource
{
    private const string Read = "org_brand";
    private const string Preview = "org_brand_preview";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Read, 1, Access.Business, [Permissions.Settings.Read], null, [])
        {
            Exposure = CapabilityExposure.Organization,
            Screen = OrganizationBrandScreenSource.Key,
            Routes = ["GET api/organization/brand"],
        },
        new(Preview, 1, Access.Business, [Permissions.Settings.Manage], null,
            [.. OrganizationBrandProposalResolver.Fields.Select(field => new CapabilityParameter(field.Name, "string") { TextLimit = field.MaxLength })])
        {
            Exposure = CapabilityExposure.Organization,
            Screen = OrganizationBrandScreenSource.Key,
            Routes = [],
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        var current = await brands.GetAsync(cancellationToken);
        if (current.IsFailure) return current.Error;
        var brand = current.Value;
        return capability.Key switch
        {
            Read => CapabilityValue.Of(brand, Project(brand)),
            Preview => Simulate(brand, arguments),
            _ => throw new ArgumentOutOfRangeException(nameof(capability)),
        };
    }

    private static Result<CapabilityData> Simulate(OrganizationBrandResponse brand, CapabilityArguments arguments)
    {
        var changes = OrganizationBrandProposalResolver.Resolve(arguments.Json.EnumerateObject()
            .Select(property => new AssistantActionInput(property.Name, property.Value)));
        if (changes.IsFailure) return changes.Error;
        var proposal = OrganizationBrandProposalResolver.Apply(changes.Value, brand.Colors, brand.Font, brand.Version);
        var choices = OrganizationBrandBuilder.Choices(proposal.Colors!);
        var preview = new OrganizationBrandPreview(brand.Id, brand.Version, new(brand.Version, brand.Colors, brand.Font),
            proposal.Colors!, proposal.Font!, OrganizationBrandBuilder.Adjustments(choices), OrganizationBrandScreenSource.Path);
        return CapabilityValue.Of(preview, new CapabilityAssistantProjection(preview, Array.Empty<CapabilitySubject>()));
    }

    private static CapabilityAssistantProjection Project(OrganizationBrandResponse brand)
    {
        CapabilitySubject[] subjects = brand.SavedByUserId is { } author ? [CapabilitySubject.Account(author, brand.SavedBy)] : [];
        return new(new
        {
            brand.Id,
            brand.Version,
            brand.Colors,
            brand.Font,
            brand.Adjustments,
            brand.SavedAtUtc,
            brand.SavedBy,
            Revisions = brand.Revisions.Select(row => new { row.Number, row.Colors, row.Font, row.SavedAtUtc }).ToArray(),
        }, subjects);
    }
}
