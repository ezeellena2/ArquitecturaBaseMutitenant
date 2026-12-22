using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppTemplateCoexistenceTests(ApiFactory factory)
{
    [Fact]
    public async Task A_legacy_account_refresh_cannot_erase_an_outstanding_operation_or_review()
    {
        var ct = TestContext.Current.CancellationToken;
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, ct);
        Assert.True(connected.IsSuccessStatusCode);
        await using var scope = host.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        using var tenant = sp.GetRequiredService<ITenantScope>().Enter(tenantId);
        var account = Assert.Single(await sp.GetRequiredService<IWhatsAppChannelReader>().ListTemplateAccountsAsync(false, ct));
        var db = sp.GetRequiredService<ApplicationDbContext>();
        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-10);
        var pending = WhatsAppTemplateState.Create(account.WabaId, "cita", "es_AR", WhatsAppTemplateCategory.Utility, now);
        var manual = WhatsAppTemplateState.Create(account.WabaId, "turno", "es_AR", WhatsAppTemplateCategory.Utility, now);
        pending.RequestCreation(Guid.NewGuid(), tenantId, account.ChannelId);
        manual.RequireReview("name_taken", now);
        await sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(pending, manual);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);
        templates.Accounts[account.WabaId] = [];
        var sync = sp.GetRequiredService<IWhatsAppTemplateSyncService>();
        Assert.True((await sync.SyncAccountAsync(account, ct)).Value);
        var after = await db.Set<WhatsAppTemplateState>().AsNoTracking().Where(row => row.WabaId == account.WabaId).ToArrayAsync(ct);
        Assert.Equal(pending.OperationId, Assert.Single(after, row => row.Id == pending.Id).OperationId);
        Assert.Equal("name_taken", Assert.Single(after, row => row.Id == manual.Id).ReviewReason);
        using var duplicate = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates",
            new { name = "Cita", category = "Utility", language = "es-AR", body = "Hola", variables = Array.Empty<object>() }, ct);
        Assert.False(duplicate.IsSuccessStatusCode);
        Assert.Equal(WhatsAppErrors.TemplateNameTakenCode, (await WhatsAppAttentionJourney.JsonAsync(duplicate, ct)).GetProperty("code").GetString());
        Assert.Empty(templates.Created);
        Assert.Empty(templates.Deleted);
    }
}
