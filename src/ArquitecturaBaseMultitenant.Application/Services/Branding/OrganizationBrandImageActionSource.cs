using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>
/// Prepara quitar el logo o el ícono que está puesto. La persona lo confirma en Marca, donde ve la imagen. El destino es la
/// imagen vigente: si alguien la cambió mientras tanto, la propuesta ya no vale.
/// </summary>
internal sealed class OrganizationBrandImageActionSource(IOrganizationBrandReader brands, ITenantContext tenant) : IAssistantActionPreparationSource
{
    internal const string ActionKey = "brand.image.remove@1";
    private static readonly CultureInfo[] Languages = [CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("en")];

    private static readonly AssistantActionDefinition[] Actions =
    [
        new()
        {
            Id = "brand.image.remove",
            Version = 1,
            Kind = AssistantActionKind.Remove,
            Requirement = AssistantActionRequirement.Organization(Permissions.Settings.Manage),
            SaveRoute = "DELETE api/organization/brand/images/{kind}",
            Confirmation = AssistantActionConfirmation.RemoveConfirmation,
            ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp,
                "Un programa no puede subir el reemplazo y dejaría a la organización sin logo."),
            Screen = OrganizationBrandScreenSource.Key,
            Target = new("GET api/organization/brand"),
        },
    ];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;

    internal static string Label(BrandImageKind kind, CultureInfo? culture = null) =>
        ActionTexts.ResourceManager.GetString($"Action.{ActionKey}.Target.{kind}", culture ?? CultureInfo.CurrentUICulture)!;

    public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Result.Failure<PagedResult<AssistantActionChoiceRow>>(
            AssistantActionInputs.Invalid(request.Field, ValidationError.ErrorCode)));
    }

    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target,
        CancellationToken cancellationToken) => Task.FromResult(Result.Success<IReadOnlyList<AssistantActionField>>([]));

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var images = await CurrentAsync(cancellationToken);
        var image = draft.TargetId is { } id ? images.SingleOrDefault(row => row.Current!.Key == id)
            : images.SingleOrDefault(row => Languages.Any(language => AssistantActionInputs.Same(Label(row.Kind, language), draft.Target ?? string.Empty)));
        return image is null || draft.CompanyId is not null || draft.Values.Count != 0
            ? AssistantActionInputs.Invalid("target", BrandErrors.ImageNotFoundCode)
            : new AssistantActionResolution(draft.Action, image.Current!.Key, image.Version, []);
    }

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        var image = (await CurrentAsync(cancellationToken)).SingleOrDefault(row => row.Current!.Key == resolution.TargetId);
        return image is null ? BrandErrors.ImageNotFound
            : new AssistantActionReview(new(image.Current!.Key, Label(image.Kind), image.Version), []);
    }

    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(AssistantActionResolution resolution,
        uint? expectedVersion, bool writing, CancellationToken cancellationToken)
    {
        var review = await ReviewAsync(resolution, cancellationToken);
        if (review.IsFailure) return review.Error;
        var target = review.Value.Target!;
        if ((expectedVersion ?? resolution.BaseVersion) != target.Version) return RequestErrors.ConcurrencyConflict;
        return new AssistantActionSaveRequest(new RemoveBrandImageActionRequest(target.Id, target.Version));
    }

    // Con el logo viejo de Página pública, que todavía no es una fila de la marca, también se puede pedir.
    private async Task<IReadOnlyList<OrganizationBrandImageRow>> CurrentAsync(CancellationToken cancellationToken)
    {
        if (tenant.TenantKind != TenantKind.Business) return [];
        var rows = (await brands.ListImagesAsync(cancellationToken)).Where(row => row.Current is not null).ToList();
        if (await brands.FindLegacyLogoAsync(cancellationToken) is { } legacy)
            rows.Add(new(legacy.Key, BrandImageKind.Logo, 0, new(legacy.Key, null, null, BrandImageTone.Neutral), null));
        return rows;
    }
}
