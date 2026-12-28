using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Catálogo de Plataforma. El cambio de oferta no modifica los derechos vigentes de las organizaciones.</summary>
internal sealed class PlatformModuleService(IRequestValidator validator, IFeatureCatalog catalog, ModuleTexts texts,
    IModuleOfferReader reader, IModuleOfferRepository offers, PlatformAuditWriter audit, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<PlatformModuleService> logger) : IPlatformModuleService
{
    public Task<Result<IReadOnlyList<PlatformModuleResponse>>> ListAsync(CancellationToken ct) =>
        OperationLog.RunAsync<IReadOnlyList<PlatformModuleResponse>>(logger, clock, "ListPlatformModule", async () =>
        {
            var installed = catalog.All.Where(module => module.Supports(TenantKind.Business)).ToArray();
            var rows = await reader.ListAsync(installed, clock.GetUtcNow().UtcDateTime, ct);
            var culture = CultureInfo.CurrentUICulture;
            return installed.Select(module =>
            {
                var key = module.Key;
                var row = rows[key];
                return new PlatformModuleResponse(key, texts.Name(key, culture), texts.Description(key, culture),
                    row.Offered, row.OrganizationsOn, row.PendingRequests, row.Version, row.LastChange);
            }).OrderBy(row => row.Name, StringComparer.Create(culture, false)).ThenBy(row => row.Key, StringComparer.Ordinal).ToArray();
        });

    public Task<Result<VersionResponse>> UpdateAsync(string key, UpdateModuleOfferRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "UpdatePlatformModule", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var module = catalog.All.SingleOrDefault(row => row.Key == key && row.Supports(TenantKind.Business));
            if (module is null) return TenantFeatureErrors.NotFound;
            try
            {
                var result = await unitOfWork.ExecuteInTransactionAsync(token => WriteAsync(module, request, token),
                    CommitPolicy.OnSuccess, ct);
                return VersionResponse.Of(result);
            }
            catch (UniqueConstraintViolationException error) when (error.ConstraintName == UniqueKeys.ModuleOffer)
            {
                throw new ConcurrencyConflictException("The initial module offer changed concurrently.", error);
            }
        });

    private async Task<Result<ModuleOffer>> WriteAsync(FeatureDefinition module, UpdateModuleOfferRequest request, CancellationToken ct)
    {
        var offer = await offers.FindForUpdateAsync(module.Key, ct);
        var expected = request.Version!.Value;
        if ((offer?.Version ?? 0) != expected) throw new ConcurrencyConflictException();
        var previous = offer?.IsOffered;
        if (offer is null)
        {
            offer = ModuleOffer.Create(module, request.Offered!.Value, request.Reason!);
            offers.Add(offer);
        }
        else
        {
            offer.Update(request.Offered!.Value, request.Reason!);
            offers.MarkUpdated(offer, expected);
        }
        var changes = new SecurityEventChanges();
        changes.AddSubject("moduleOffers." + module.Key, offer.Id);
        changes.AddBoolean("moduleOffers." + module.Key + ".offered", previous, offer.IsOffered);
        audit.RecordModuleOffer(offer.Reason, changes);
        return offer;
    }

    public Task<Result<PagedResult<PlatformModuleRequestResponse>>> ListRequestsAsync(ListModuleRequestsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<PlatformModuleRequestResponse>>(logger, clock, "ListRequestsPlatformModule", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return new PagedResult<PlatformModuleRequestResponse>([], request.Page, request.PageSize, 0);
        });

    public Task<Result<ModuleRequestFilterCounts>> CountRequestsAsync(ListModuleRequestsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<ModuleRequestFilterCounts>(logger, clock, "CountRequestsPlatformModule", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return new ModuleRequestFilterCounts(0, [], []);
        });

    public Task<Result<VersionResponse>> ApproveAsync(Guid id, ApproveModuleRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "ApprovePlatformModule", () =>
            Task.FromResult<Result<VersionResponse>>(ModuleRequestErrors.NotFound));

    public Task<Result<VersionResponse>> RejectAsync(Guid id, RejectModuleRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "RejectPlatformModule", () =>
            Task.FromResult<Result<VersionResponse>>(ModuleRequestErrors.NotFound));
}
