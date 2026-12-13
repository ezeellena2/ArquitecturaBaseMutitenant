using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ManualJobsGroup.Name)]
public sealed class FormDocumentAccountDeletionTests(ManualJobsFixture fixture)
{
    [Fact]
    public async Task Removing_the_sender_of_an_unsubmitted_document_releases_only_its_reference()
    {
        var ct = TestContext.Current.CancellationToken;
        var organization = Tenant.CreateBusiness("Organización de documentos", requiresApproval: false);
        Assert.True(organization.Activate().IsSuccess);
        var sender = Guid.NewGuid();
        var now = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(organization.Id, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var files = services.GetRequiredService<StoredFileWriter>();
        var created = await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            db.Tenants.Add(organization);
            var file = files.Add(new VerifiedFile("whatsapp:chat", Guid.NewGuid().ToString("N"), null, "archivo.pdf",
                FileMediaTypes.Pdf, 1, new string('a', 64), null, null, organization.Id));
            return Task.FromResult(Result.Success(file.Id));
        }, CommitPolicy.OnSuccess, ct);
        var document = FormDocument.Receive(created.Value, Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal, sender, null, now);
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            Assert.True(await files.TryRetainAsync(document.FileId, FormDocument.FileUse, document.Id, token));
            services.GetRequiredService<IFormDocumentRepository>().Add(document);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);

        var participant = ActivatorUtilities.CreateInstance<FormDocumentAccountDeletionParticipant>(services);
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await participant.ExecuteAsync(new AccountDeletionContext(sender, now, organization.Id, TenantKind.Business), token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);

        Assert.False(await db.Set<FormDocument>().AnyAsync(row => row.Id == document.Id, ct));
        Assert.False(await db.Set<StoredFileLink>().AnyAsync(row => row.ResourceId == document.Id, ct));
        var original = await db.Set<StoredFile>().AsNoTracking().SingleAsync(row => row.Id == document.FileId, ct);
        Assert.Null(original.PrimaryReleasedAtUtc);
        Assert.Null(original.ReleasedAtUtc);
    }
}
