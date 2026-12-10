using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

internal static class ContractExamplePhoto
{
    internal static byte[] Create()
    {
        using var bitmap = new SKBitmap(20, 20);
        bitmap.Erase(SKColors.Coral);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    internal static async Task<VerifiedFile> StageAsync(IFileIntake intake, string use, string name, CancellationToken ct)
    {
        var photo = Create();
        using var content = new MemoryStream(photo);
        var received = await intake.IntakeAsync(use, content, new DeclaredFile(name, FileMediaTypes.Png, photo.Length), photo.Length, ct);
        return Assert.IsType<VerifiedFile>(received.File);
    }

    internal static async Task<Guid> StoreAsync(IServiceProvider services, string use, string name, Action<Guid> link, CancellationToken ct)
    {
        var intake = services.GetRequiredService<IFileIntake>();
        var file = await StageAsync(intake, use, name, ct);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var stored = services.GetRequiredService<StoredFileWriter>().Add(file);
            link(stored.Id);
            return Task.FromResult(Result.Success(stored.Id));
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess);
        await intake.ConfirmAsync(file, ct);
        return saved.Value;
    }
}
