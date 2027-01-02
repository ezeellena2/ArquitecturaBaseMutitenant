using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>El logo y el ícono se guardan apenas se suben. Los archivos se preparan antes de abrir la transacción.</summary>
internal sealed partial class OrganizationBrandImageService(IOrganizationBrandReader reader, OrganizationBrandImageWriter writer,
    BrandImageResolver images, IFileIntake intake, IStoredFileService files, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<OrganizationBrandImageService> logger) : IOrganizationBrandImageService
{
    public Task<Result<OrganizationBrandImageResponse>> UploadAsync(UploadOrganizationBrandImageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<OrganizationBrandImageResponse>(logger, clock, "UploadOrganizationBrandImage", async () =>
        {
            if (request.Version is not { } version) return FieldErrors.Validation("version", ValidationTexts.Required);
            if (request.Content is not { } content) return FieldErrors.Validation("file", ValidationTexts.Required);
            var received = await ReceiveAsync(request.Kind, content, cancellationToken);
            if (received.File is not { } file)
                return received.Rejection == FileIntakeRejection.TooLarge
                    ? FieldErrors.On(BrandErrors.ImageInvalid, "file", ErrorTexts.Get(BrandErrors.ImageTooLargeCode))
                    : FieldErrors.On(BrandErrors.ImageInvalid, "file",
                        request.Kind == BrandImageKind.Icon ? ValidationTexts.BrandIconInvalid : ValidationTexts.BrandLogoInvalid);
            var ready = await images.ReadAsync(file.StorageKey, file.MediaType, cancellationToken);
            return Response(await SaveAsync(new(request.Kind, BrandImageAction.Uploaded, version, file, Content: ready), cancellationToken));
        });
    }

    public Task<Result<OrganizationBrandImageResponse>> RestoreAsync(BrandImageKind kind, uint? version, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<OrganizationBrandImageResponse>(logger, clock, "RestoreOrganizationBrandImage", async () =>
        {
            if (version is not { } expected) return FieldErrors.Validation("version", ValidationTexts.Required);
            // La versión que se compara adentro asegura que la anterior sigue siendo esta.
            var previous = await FindAsync(kind, cancellationToken) is { Previous: { } image }
                ? await images.FindAsync(image.Key, cancellationToken) : null;
            return Response(await SaveAsync(new(kind, BrandImageAction.Restored, expected, Content: previous), cancellationToken));
        });

    public Task<Result> RemoveAsync(BrandImageKind kind, uint? version, CancellationToken cancellationToken) =>
        ChangeAsync("RemoveOrganizationBrandImage", kind, BrandImageAction.Removed, version, cancellationToken);

    public Task<Result> ForgetPreviousAsync(BrandImageKind kind, uint? version, CancellationToken cancellationToken) =>
        ChangeAsync("DeletePreviousOrganizationBrandImage", kind, BrandImageAction.PreviousDeleted, version, cancellationToken);

    public Task<Result<StoredFileResponse>> OpenAsync(BrandImageKind kind, Guid key, CancellationToken cancellationToken) =>
        OperationLog.RunQuietAsync<StoredFileResponse>(logger, clock, "OpenOrganizationBrandImage", async () =>
        {
            if (await FindAsync(kind, cancellationToken) is { } row)
                return await files.OpenAsync(BrandFileUseContributor.Use, new StoredFileReadTarget(key, row.Id),
                    StoredFileVariant.Content, cancellationToken);
            if (kind != BrandImageKind.Logo || await reader.FindLegacyLogoAsync(cancellationToken) is not { } legacy || legacy.Key != key)
                return BrandErrors.ImageNotFound;
            return new StoredFileResponse(new MemoryStream(legacy.Content.Bytes, writable: false), legacy.Content.MediaType,
                FormattingTexts.DownloadFileName, StoredFileDelivery.Inline);
        });

    private Task<Result> ChangeAsync(string operation, BrandImageKind kind, BrandImageAction action, uint? version,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, operation, async () =>
        {
            if (version is not { } expected) return FieldErrors.Validation("version", ValidationTexts.Required);
            var saved = await SaveAsync(new(kind, action, expected), cancellationToken);
            return saved.IsFailure ? saved.Error : Result.Success();
        });

    private async Task<Result<OrganizationBrandImage>> SaveAsync(BrandImageChange change, CancellationToken cancellationToken)
    {
        var legacy = change is { Kind: BrandImageKind.Logo, Version: 0 } ? await reader.FindLegacyLogoAsync(cancellationToken) : null;
        if (legacy is not null)
        {
            // Un logo viejo que ya no sirve no frena el cambio: no queda como anterior.
            using var content = new MemoryStream(legacy.Content.Bytes, writable: false);
            change = change with { HadLegacy = true, Legacy = (await ReceiveAsync(change.Kind, content, cancellationToken)).File };
        }

        // Si no se sabe cómo terminó el guardado, los archivos quedan en el diario y los revisa la limpieza común.
        var saved = await unitOfWork.ExecuteInTransactionAsync(ct => writer.ChangeAsync(change, ct), CommitPolicy.OnSuccess, cancellationToken);
        foreach (var file in new[] { change.File, change.Legacy }.OfType<VerifiedFile>())
        {
            try
            {
                if (saved.IsSuccess) await intake.ConfirmAsync(file, CancellationToken.None);
                else await intake.DiscardAsync(file, CancellationToken.None);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                LogJournalFailure(logger, exception.GetType().Name);
            }
        }
        return saved;
    }

    private Task<FileIntakeResult> ReceiveAsync(BrandImageKind kind, Stream content, CancellationToken cancellationToken)
    {
        var variant = kind == BrandImageKind.Icon ? BrandFileUseContributor.Icon : BrandFileUseContributor.Logo;
        return intake.IntakeAsync(BrandFileUseContributor.Use, content, new DeclaredFile(variant) { ImageVariant = variant },
            BrandFileUseContributor.MaxUploadBytes, cancellationToken);
    }

    private async Task<OrganizationBrandImageRow?> FindAsync(BrandImageKind kind, CancellationToken cancellationToken) =>
        (await reader.ListImagesAsync(cancellationToken)).SingleOrDefault(row => row.Kind == kind);

    private static Result<OrganizationBrandImageResponse> Response(Result<OrganizationBrandImage> saved) => saved.IsFailure ? saved.Error
        : new OrganizationBrandImageResponse(saved.Value.Version, BrandImageResponse.Of(saved.Value.Current), BrandImageResponse.Of(saved.Value.Previous));

    [LoggerMessage(Level = LogLevel.Warning, Message = "A brand image remains pending in the file journal ({ExceptionType}).")]
    private static partial void LogJournalFailure(ILogger logger, string exceptionType);
}
