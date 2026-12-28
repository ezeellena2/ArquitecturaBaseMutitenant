using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>La copia depende del vínculo histórico, nunca de quién verifica el número hoy ni de que el módulo esté habilitado.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppDataExportSourceTests(ApiFactory factory)
{
    [Fact]
    public async Task Retained_messages_are_exported_from_the_exact_instant_the_account_linked_the_chat()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var person = await AccountJourney.RegisterAsync(factory, client, ct);
        var businessId = await OrganizationJourney.StageAsync(factory, person, "Consultorio", ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var spaces = await scope.ServiceProvider.GetRequiredService<IUserTenantAccessReader>().ListForUserAsync(person.UserId, ct);
        var personalId = Assert.Single(spaces, value => value.Kind == TenantKind.Personal).TenantId;
        var channel = await WhatsAppQueryCountSeed.SeedChannelAsync(factory, businessId);
        var linkedAtUtc = WhatsAppQueryCountSeed.NowUtc(factory);
        var chat = WhatsAppChat.ForMember(channel.Id, WhatsAppQueryCountSeed.NewPhone(), person.UserId, linkedAtUtc.AddMinutes(-1));
        await WhatsAppQueryCountSeed.SaveAsync(factory, businessId, (_, db) => db.Add(chat));
        var link = WhatsAppConversationLink.Create(personalId, chat.Id, person.UserId, null, "Consultorio", channel.DisplayNumber!, linkedAtUtc);
        await WhatsAppQueryCountSeed.SaveSharedAsync(factory, businessId, (_, db) => db.AddRange(link,
            WhatsAppLinkedMessage.Copy(link, WhatsAppMessageDirection.Inbound, "antes", null, linkedAtUtc.AddMicroseconds(-1)),
            WhatsAppLinkedMessage.Copy(link, WhatsAppMessageDirection.Inbound, "al vincular", null, linkedAtUtc)));

        var export = await AccountDataExportFixture.ReadAsync(factory, person.UserId, ct);
        var message = Assert.Single(export.GetProperty("messages").EnumerateArray());
        Assert.Equal("al vincular", message.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Only_the_original_account_gets_its_linked_copy_after_a_phone_changes_owner()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var other = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var original = await AccountJourney.RegisterAsync(factory, client, ct);
        var current = await AccountJourney.RegisterAsync(factory, other, ct);
        var businessId = await OrganizationJourney.StageAsync(factory, current, "Consultorio", ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var spaces = await scope.ServiceProvider.GetRequiredService<IUserTenantAccessReader>().ListForUserAsync(original.UserId, ct);
        var personalId = Assert.Single(spaces, value => value.Kind == TenantKind.Personal).TenantId;
        var channel = await WhatsAppQueryCountSeed.SeedChannelAsync(factory, businessId);
        var nowUtc = WhatsAppQueryCountSeed.NowUtc(factory);
        var number = WhatsAppQueryCountSeed.NewPhone();
        var contact = WhatsAppCustomer.Create(number, nowUtc);
        var chat = WhatsAppChat.ForCustomer(channel.Id, number, contact.Id, nowUtc);
        var unlinked = WhatsAppChat.ForCustomer(channel.Id, WhatsAppQueryCountSeed.NewPhone(), contact.Id, nowUtc);
        await WhatsAppQueryCountSeed.SaveAsync(factory, businessId, (_, db) => db.AddRange(contact, chat, unlinked));
        var link = WhatsAppConversationLink.Create(personalId, chat.Id, original.UserId, null, "Consultorio", channel.DisplayNumber!, nowUtc.AddYears(-21));
        var removed = WhatsAppConversationLink.Create(personalId, unlinked.Id, original.UserId, null, "Retirado", channel.DisplayNumber!, nowUtc);
        removed.Unlink();
        await WhatsAppQueryCountSeed.SaveSharedAsync(factory, businessId, (_, db) =>
        {
            db.AddRange(link, removed);
            for (var index = 0; index < 110; index++)
                db.Add(WhatsAppLinkedMessage.Copy(link, WhatsAppMessageDirection.Inbound, $"personal-{index}", null, nowUtc));
            db.Add(WhatsAppLinkedMessage.Copy(removed, WhatsAppMessageDirection.Inbound, "desvinculado", null, nowUtc));
            db.Add(WhatsAppLinkedMessage.Copy(link, WhatsAppMessageDirection.Outbound, "vencido", null, nowUtc.AddYears(-20)));
            db.Add(WhatsAppLinkedMessage.CopyForm(link, WhatsAppMessageDirection.Inbound, "respuesta", _ => "datos privados", nowUtc));
        });
        await WhatsAppQueryCountSeed.SaveAsync(factory, null, (_, db) =>
        {
            var method = LoginMethod.CreatePhone(current.UserId, number);
            method.Verify(nowUtc);
            db.Add(method);
        });

        var export = await AccountDataExportFixture.ReadAsync(factory, original.UserId, ct);
        var rows = export.GetProperty("messages").EnumerateArray().ToArray();
        Assert.Equal(110, rows.Length);
        Assert.Equal(110, rows.Select(row => row.GetProperty("text").GetString()).Distinct().Count());
        Assert.All(rows, row => Assert.StartsWith("personal-", row.GetProperty("text").GetString()));
        Assert.Equal("Consultorio", Assert.Single(export.GetProperty("organizations").EnumerateArray()).GetProperty("name").GetString());
        var recycled = await AccountDataExportFixture.ReadAsync(factory, current.UserId, ct);
        Assert.Empty(recycled.GetProperty("messages").EnumerateArray());
        Assert.DoesNotContain("personal-", recycled.ToString());
    }
}
