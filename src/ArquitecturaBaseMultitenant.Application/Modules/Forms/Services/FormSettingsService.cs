using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormSettingsService(IFormSettingsReader reader, IFormSettingsRepository repository, FormSettingsResolver resolver,
    IUnitOfWork unitOfWork, IRequestValidator validator, PlatformSettingsAuditWriter audit, TimeProvider clock,
    ILogger<FormSettingsService> logger) : IFormSettingsService
{
    public Task<Result<FormOrganizationSettingsResponse>> GetOrganizationAsync(CancellationToken ct) =>
        OperationLog.RunAsync<FormOrganizationSettingsResponse>(logger, clock, "FormSettingsGetOrganization",
            async () => await resolver.ReadOrganizationAsync(ct));

    public Task<Result<FormPlatformSettingsResponse>> GetPlatformAsync(CancellationToken ct) =>
        OperationLog.RunAsync<FormPlatformSettingsResponse>(logger, clock, "FormSettingsGetPlatform", async () =>
        {
            var row = await reader.FindPlatformAsync(ct);
            return new FormPlatformSettingsResponse(row?.MaxFileMiB ?? FormFileLimits.DefaultFileMiB, row?.Version ?? 0);
        });

    public Task<Result<VersionResponse>> UpdateOrganizationAsync(UpdateFormSettingsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "FormSettingsUpdateOrganization", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<FormOrganizationSettings>>(async token =>
            {
                var existing = await repository.GetOrganizationForUpdateAsync(request.Version!.Value, token);
                var maximum = (await resolver.OrganizationCeilingAsync(token)).Count!.Value;
                var row = existing ?? FormOrganizationSettings.Create();
                var updated = row.Update(request.MaxFileMiB!.Value, maximum);
                if (updated.IsFailure) return InvalidSize(maximum);
                if (existing is null) repository.Add(row); else repository.MarkUpdated(row);
                return row;
            }, CommitPolicy.OnSuccess, ct);
            return VersionResponse.Of(saved);
        });

    public Task<Result<VersionResponse>> UpdatePlatformAsync(UpdateFormSettingsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "FormSettingsUpdatePlatform", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<FormPlatformSettings>>(async token =>
            {
                var existing = await repository.GetPlatformForUpdateAsync(request.Version!.Value, token);
                var row = existing ?? FormPlatformSettings.Create();
                var before = row.MaxFileMiB;
                var updated = row.Update(request.MaxFileMiB!.Value);
                if (updated.IsFailure) return InvalidSize(FormFileLimits.MaxFileMiB);
                if (existing is null) repository.Add(row); else repository.MarkUpdated(row);
                var changes = new SecurityEventChanges();
                changes.AddCount("formsMaxFileMiB", before, row.MaxFileMiB);
                audit.Record("Forms platform settings changed", changes);
                return row;
            }, CommitPolicy.OnSuccess, ct);
            return VersionResponse.Of(saved);
        });

    private static ValidationError InvalidSize(int maximum) => FieldErrors.On(FormSettingsErrors.Invalid,
        nameof(UpdateFormSettingsRequest.MaxFileMiB), DisplayFormatter.FormatResource(
            FormsTexts.Get("Forms.Settings.Invalid.Range"), CultureInfo.CurrentCulture, maximum));
}
