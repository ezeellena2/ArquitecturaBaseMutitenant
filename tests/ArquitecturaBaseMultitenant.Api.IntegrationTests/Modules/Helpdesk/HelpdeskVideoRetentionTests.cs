using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>H6. El vencimiento retira el manifiesto, pero solo libera el archivo que nunca pasó a un pedido.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskVideoRetentionTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Cleanup_measures_grace_from_expiry_and_keeps_the_transferred_video()
    {
        using var installed = HelpdeskTestHost.Installed(factory);
        using var host = installed.WithWebHostBuilder(builder => SignalQueue.Install(builder, TimeSpan.Zero, typeof(DeleteStoredFiles)));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await OrganizationJourney.StageAsync(host, account, "Retención de videos", Ct);
        await using var scope = HelpdeskPermissionChange.Open(host.Services, tenant);
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var seed = await SeedAsync(services, account.UserId);
        Assert.Equal(4, await db.Set<HelpdeskVideoBlock>().CountAsync(row => row.TenantId == tenant, Ct));

        // No hay pedidos vencidos en esta organización. El barrido debe encontrarla por los permisos.
        await using (var run = host.Services.CreateAsyncScope())
            Assert.Equal(JobRunOutcome.Completed,
                (await run.ServiceProvider.GetRequiredService<IHelpdeskRetention>().RunAsync(false, Ct)).Outcome);

        var survivors = new[] { seed.Active, seed.Grace }.Order().ToArray();
        var grants = await db.Set<HelpdeskVideoGrant>().Where(row => row.TenantId == tenant).Select(row => row.Id).ToArrayAsync(Ct);
        var blocks = await db.Set<HelpdeskVideoBlock>().Where(row => row.TenantId == tenant).Select(row => row.GrantId).ToArrayAsync(Ct);
        Assert.Equal(survivors, grants.Order());
        Assert.Equal(survivors, blocks.Order());
        var files = db.Set<StoredFile>().AsNoTracking();
        var abandoned = await files.SingleAsync(file => file.Id == seed.Abandoned, Ct);
        Assert.NotNull(abandoned.ReleasedAtUtc);
        await HelpdeskFileDeletion.DeliverAsync(host, tenant, abandoned.Id, Ct);
        var kept = await files.SingleAsync(file => file.Id == seed.Attached, Ct);
        Assert.Null(kept.PrimaryReleasedAtUtc);
        Assert.Null(kept.ReleasedAtUtc);
        Assert.True(await db.Set<HelpdeskRequestFile>().AnyAsync(link => link.RequestId == seed.Request && link.FileId == kept.Id, Ct));
        var store = services.GetRequiredService<IFileStore>();
        await using var removed = await store.OpenReadAsync(abandoned.StorageKey, Ct);
        Assert.Null(removed);
        await using var remaining = await store.OpenReadAsync(kept.StorageKey, Ct);
        Assert.NotNull(remaining);
        Assert.Equal(kept.ByteLength, remaining.Length);
    }

    private sealed record Seed(Guid Request, Guid Abandoned, Guid Attached, Guid Active, Guid Grace);

    private static async Task<Seed> SeedAsync(IServiceProvider services, Guid user)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var files = services.GetRequiredService<StoredFileWriter>();
        var intake = services.GetRequiredService<IFileIntake>();
        var requests = services.GetRequiredService<IHelpdeskRequestRepository>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var period = (await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(user, Ct))!.PeriodId!.Value;
        var unused = await StageAsync(intake, "abandonado.mp4");
        var transferred = await StageAsync(intake, "pedido.mp4");
        var cutoff = now.AddHours(-24);
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var old = AddGrant(cutoff.AddMinutes(-5));
            var spent = AddGrant(cutoff.AddMinutes(-1));
            var active = AddGrant(now + HelpdeskVideoGrant.Lifetime);
            // Creada hace más de 24 horas, pero vencida hace menos de 24.
            var grace = AddGrant(cutoff.AddMinutes(10));
            var abandoned = files.Add(unused).Id;
            var attached = files.Add(transferred).Id;
            old.Complete(abandoned);
            spent.Complete(attached);
            var submitted = spent.CreatedAtUtc.AddMinutes(1);
            Assert.Equal(attached, spent.Consume(submitted));
            var request = HelpdeskRequest.Create(user, period, HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem,
                "Pedido con video", "Contenido ficticio", HelpdeskVisibility.Private, submitted).Value;
            requests.Add(request, HelpdeskParticipant.ForAuthor(request));
            requests.AddCapture(HelpdeskRequestFile.Create(request.Id, attached, 0));
            return Task.FromResult(Result.Success(new Seed(request.Id, abandoned, attached, active.Id, grace.Id)));
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
        await intake.ConfirmAsync(unused, Ct);
        await intake.ConfirmAsync(transferred, Ct);
        return result.Value;

        HelpdeskVideoGrant AddGrant(DateTime expires)
        {
            var grant = HelpdeskVideoGrant.Create(Guid.CreateVersion7(), user, period, unused.ByteLength,
                expires - HelpdeskVideoGrant.Lifetime, expires, null);
            db.Add(grant);
            db.Add(HelpdeskVideoBlock.Create(grant, 0, checked((int)grant.ByteLength), Guid.NewGuid().ToString("N")));
            return grant;
        }
    }

    private static async Task<VerifiedFile> StageAsync(IFileIntake intake, string name)
    {
        // Contenedor sintético con una pista de video. El borrado no requiere codecs instalados.
        byte[] bytes =
        [
            0, 0, 0, 16, .. "ftypmp42"u8, 0, 0, 0, 0,
            0, 0, 0, 44, .. "moov"u8, 0, 0, 0, 36, .. "trak"u8,
            0, 0, 0, 28, .. "mdia"u8, 0, 0, 0, 20, .. "hdlr"u8,
            0, 0, 0, 0, 0, 0, 0, 0, .. "vide"u8,
        ];
        await using var content = new MemoryStream(bytes);
        var declared = new DeclaredFile(name, FileMediaTypes.VideoMp4, bytes.Length);
        var result = await intake.IntakeAsync(HelpdeskVideoGrant.Use, content, declared, bytes.Length, Ct);
        return Assert.IsType<VerifiedFile>(result.File);
    }
}
