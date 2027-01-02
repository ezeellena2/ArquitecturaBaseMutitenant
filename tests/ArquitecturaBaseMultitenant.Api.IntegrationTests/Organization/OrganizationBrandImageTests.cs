using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Services.Branding;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.PublicSite;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

/// <summary>El logo y el ícono: se guardan al subirlos, se recuperan, no los ve otra organización y salen afuera solo si se puede.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class OrganizationBrandImageTests(ApiFactory factory)
{
    private const string Images = "/api/organization/brand/images";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_logo_is_saved_on_upload_replaced_removed_restored_and_forgotten_with_its_own_version()
    {
        using var client = Client();
        await SignInAsync(client);
        var first = await UploadAsync(client, "logo", Png(1600, 400, SKColors.White), 0);
        var logo = first.GetProperty("current");
        Assert.Equal(800, logo.GetProperty("width").GetInt32());
        Assert.Equal(200, logo.GetProperty("height").GetInt32());
        Assert.Equal("Light", logo.GetProperty("tone").GetString());
        Assert.Equal(JsonValueKind.Null, first.GetProperty("previous").ValueKind);

        // Los colores tienen otra versión: subir el logo no choca con quien los está eligiendo.
        using var colors = await client.PutAsJsonAsync("/api/organization/brand", new { colors = new { primary = "#123456" }, font = "inter", version = 0 }, Ct);
        Assert.Equal(HttpStatusCode.OK, colors.StatusCode);
        var summary = (await client.GetFromJsonAsync<JsonElement>("/api/me", Ct)).GetProperty("organizationBrand");
        Assert.Equal(Key(first, "current"), summary.GetProperty("logo").GetProperty("key").GetGuid());

        using var image = await client.GetAsync($"{Images}/logo/{Key(first, "current")}", Ct);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
        Assert.True(image.Headers.CacheControl is { Private: true, NoCache: true, NoStore: false });
        using var again = new HttpRequestMessage(HttpMethod.Get, $"{Images}/logo/{Key(first, "current")}");
        again.Headers.IfNoneMatch.Add(image.Headers.ETag!);
        using var unchanged = await client.SendAsync(again, Ct);
        Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);

        using (var stale = await SendAsync(client, "logo", Png(200, 100, SKColors.Red), 0)) Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var second = await UploadAsync(client, "logo", Png(200, 100, SKColors.Red), Version(first));
        Assert.Equal(Key(first, "current"), Key(second, "previous"));

        using (var removed = await client.DeleteAsync($"{Images}/logo?version={Version(second)}", Ct)) Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        var empty = await LogoAsync(client);
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("current").ValueKind);
        Assert.Equal(Key(second, "current"), Key(empty, "previous"));
        // La que se reemplazó dos veces ya no existe, tampoco para quien administra.
        using (var gone = await client.GetAsync($"{Images}/logo/{Key(first, "current")}", Ct)) Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);

        using var restore = await client.PostAsJsonAsync($"{Images}/logo/previous", new { version = Version(empty) }, Ct);
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        var restored = await restore.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(Key(second, "current"), Key(restored, "current"));
        using var missing = await client.DeleteAsync($"{Images}/logo/previous?version={Version(restored)}", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);

        var third = await UploadAsync(client, "logo", Png(300, 100, SKColors.Black), Version(restored));
        Assert.Equal("Dark", third.GetProperty("current").GetProperty("tone").GetString());
        using (var forgotten = await client.DeleteAsync($"{Images}/logo/previous?version={Version(third)}", Ct)) Assert.Equal(HttpStatusCode.NoContent, forgotten.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await LogoAsync(client)).GetProperty("previous").ValueKind);

        var audit = (await client.GetFromJsonAsync<JsonElement>("/api/organization/audit?period=all&limit=50", Ct)).GetProperty("items")
            .EnumerateArray().Where(row => row.GetProperty("entityType").GetString() == "OrganizationBrandImage")
            .Select(row => row.GetProperty("actionText").GetString()).ToArray();
        Assert.Equal(["Borró el logo anterior", "Subió el logo", "Volvió al logo anterior", "Quitó el logo", "Subió el logo", "Subió el logo"], audit);
    }

    [Fact]
    public async Task Changing_the_logo_every_month_for_ten_years_keeps_one_row_and_two_files()
    {
        using var client = Client();
        var tenantId = await SignInAsync(client);
        uint version = 0;
        for (var month = 0; month < 120; month++)
            version = Version(await UploadAsync(client, "logo", Png(20 + month, 20, SKColors.Red), version));

        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await db.OrganizationBrandImages.CountAsync(Ct));
        // Los demás quedaron liberados: los borra la cola común.
        Assert.Equal(2, await db.Set<StoredFile>().CountAsync(file => file.Use == "brand:image" && file.PrimaryReleasedAtUtc == null, Ct));
    }

    [Fact]
    public async Task Two_uploads_at_once_keep_only_one()
    {
        using var client = Client();
        await SignInAsync(client);
        using var other = Client();
        other.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;
        var writes = await Task.WhenAll(SendAsync(client, "logo", Png(200, 100, SKColors.Red), 0), SendAsync(other, "logo", Png(200, 100, SKColors.Blue), 0));
        // La misma persona espera su turno (429) o llega con la versión vieja (409).
        Assert.Single(writes, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(writes, response => response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.TooManyRequests);
        foreach (var write in writes) write.Dispose();
        Assert.Equal(JsonValueKind.Null, (await LogoAsync(client)).GetProperty("previous").ValueKind);
    }

    [Fact]
    public async Task What_is_not_a_valid_image_is_rejected_at_its_field_and_nothing_is_saved()
    {
        using var client = Client();
        await SignInAsync(client);
        foreach (var (kind, bytes) in new (string, byte[])[]
        {
            ("logo", "<svg xmlns='http://www.w3.org/2000/svg'/>"u8.ToArray()), ("logo", Png(200, 100, SKColors.Red)[..60]),
            ("logo", Png(1, 5000, SKColors.Red)), ("icon", Png(200, 100, SKColors.Red)), ("icon", Png(32, 32, SKColors.Red)),
        })
        {
            using var rejected = await SendAsync(client, kind, bytes, 0);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            var problem = await rejected.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal("Branding.Image.Invalid", problem.GetProperty("code").GetString());
            Assert.True(problem.GetProperty("errors").TryGetProperty("file", out _));
        }

        using var heavy = await SendAsync(client, "logo", new byte[5 * 1024 * 1024], 0);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, heavy.StatusCode);
        Assert.Equal(0u, Version(await LogoAsync(client)));
        var icon = await UploadAsync(client, "icon", Png(64, 64, SKColors.Red), 0);
        Assert.Equal(256, icon.GetProperty("current").GetProperty("width").GetInt32());
    }

    [Fact]
    public async Task Any_member_sees_the_current_image_only_settings_sees_the_previous_and_another_organization_sees_none()
    {
        using var owner = Client();
        var tenantId = await SignInAsync(owner);
        var first = await UploadAsync(owner, "logo", Png(200, 100, SKColors.Red), 0);
        var second = await UploadAsync(owner, "logo", Png(200, 100, SKColors.Blue), Version(first));
        using var member = Client();
        var account = await AccountJourney.RegisterAsync(factory, member, Ct);
        await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        await AccountJourney.AuthorizeAsync(member, "business", Ct, tenantId);
        using var other = Client();
        await SignInAsync(other);

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(member, Key(second, "current")));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(member, Key(second, "previous")));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(owner, Key(second, "previous")));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(other, Key(second, "current")));
        using var denied = await SendAsync(member, "logo", Png(200, 100, SKColors.Green), Version(second));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        // Con la caché caliente, cada sesión sigue viendo lo suyo.
        var me = await other.GetFromJsonAsync<JsonElement>("/api/me", Ct);
        Assert.True(!me.TryGetProperty("organizationBrand", out var brand) || brand.ValueKind == JsonValueKind.Null);

        async Task<HttpStatusCode> StatusAsync(HttpClient client, Guid key)
        {
            using var response = await client.GetAsync($"{Images}/logo/{key}", Ct);
            return response.StatusCode;
        }
    }

    [Fact]
    public async Task The_published_site_shows_the_brand_of_its_address_and_a_block_leaves_only_the_name_outside()
    {
        using var owner = Client();
        var tenantId = await SignInAsync(owner);
        await UploadAsync(owner, "icon", Png(64, 64, SKColors.Red), 0);
        var logo = await UploadAsync(owner, "logo", Png(400, 100, SKColors.White), 0);
        using var colors = await owner.PutAsJsonAsync("/api/organization/brand", new { colors = new { primary = "#12355B" }, font = "poppins", version = 0 }, Ct);
        Assert.Equal(HttpStatusCode.OK, colors.StatusCode);

        // Sin página, el correo y el PDF ya llevan el logo y el color, pero no un contacto.
        var draft = await LetterheadAsync(tenantId);
        Assert.Equal("#12355B", draft.Color);
        Assert.NotNull(draft.Logo?.Plate);
        Assert.False(draft.Logo.NeedsName);
        Assert.Null(draft.Contact);

        // La página que se crea después nace con el logo.
        var slug = "marca-" + Guid.NewGuid().ToString("N")[..12];
        using var created = await owner.PutAsJsonAsync("/api/organization/public-page", new { slug, name = "Panadería Aurora", address = "San Martín 450", version = 0 }, Ct);
        var version = await SavedVersion.ReadAsync(created, Ct);
        using var visitor = factory.CreateClient(new() { BaseAddress = new Uri($"https://{slug}.localhost:5174"), AllowAutoRedirect = false });
        using (var hidden = await visitor.GetAsync("/api/public-site/icon", Ct)) Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        using var published = await owner.PostAsJsonAsync("/api/organization/public-page/publish", new { version }, Ct);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        var site = await visitor.GetFromJsonAsync<JsonElement>("/api/public-site", Ct);
        Assert.Equal("#12355B", site.GetProperty("brand").GetProperty("colors").GetProperty("primary").GetString());
        Assert.Equal("poppins", site.GetProperty("brand").GetProperty("font").GetString());
        Assert.EndsWith(Key(logo, "current").ToString("N"), site.GetProperty("logoUrl").GetString(), StringComparison.Ordinal);
        foreach (var path in new[] { site.GetProperty("logoUrl").GetString()!, site.GetProperty("brand").GetProperty("iconUrl").GetString()!, $"/api/directory/{slug}/logo" })
        {
            using var image = await visitor.GetAsync(path, Ct);
            Assert.Equal(HttpStatusCode.OK, image.StatusCode);
            Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
        }

        var message = new EmailMessage("carla@example.test", "Pedido", "<!--logo-->Panadería Aurora<!--/logo-->", "Pedido") { OrganizationLogo = true };
        var sent = await DispatchAsync(tenantId, message);
        Assert.Contains("cid:", sent.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("width=\"160\" height=\"40\"", sent.HtmlBody, StringComparison.Ordinal);
        using (var mime = MimeMessageFactory.Create(sent, new SmtpOptions { FromAddress = "sender@example.test", FromName = "Test" }))
            Assert.Single(mime.BodyParts, part => part.ContentId == sent.InlineLogo!.ContentId);

        // Plataforma bloquea entre que se encola y se manda.
        await ChangePageAsync(tenantId, page => page.ApplyModerationBlock("Moderación", Guid.NewGuid(), DateTime.UnixEpoch));
        var blocked = await DispatchAsync(tenantId, message);
        Assert.Null(blocked.InlineLogo);
        Assert.Equal(message.HtmlBody, blocked.HtmlBody);
        var letterhead = await LetterheadAsync(tenantId);
        Assert.Equal(new OrganizationLetterhead("Marca de prueba"), letterhead);
        foreach (var path in new[] { "/api/public-site", "/api/public-site/logo", "/api/public-site/icon", $"/api/directory/{slug}/logo" })
        {
            using var hidden = await visitor.GetAsync(path, Ct);
            Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        }
    }

    [Fact]
    public async Task The_logo_of_the_public_page_stays_until_someone_changes_it_and_never_comes_back()
    {
        using var owner = Client();
        var tenantId = await SignInAsync(owner);
        await ChangePageAsync(tenantId, page => page.SetLogo(Png(200, 50, SKColors.Red), "image/png"));
        var old = await LogoAsync(owner);
        Assert.Equal(0u, Version(old));
        using (var image = await owner.GetAsync($"{Images}/logo/{Key(old, "current")}", Ct)) Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.NotNull((await LetterheadAsync(tenantId)).Logo);

        using (var removed = await owner.DeleteAsync($"{Images}/logo?version=0", Ct)) Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        var empty = await LogoAsync(owner);
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("current").ValueKind);
        Assert.Equal(200, empty.GetProperty("previous").GetProperty("width").GetInt32());
        Assert.Null((await LetterheadAsync(tenantId)).Logo);
        await ChangePageAsync(tenantId, page =>
        {
            Assert.Null(page.LogoBytes);
            return Result.Success();
        });

        using var restored = await owner.PostAsJsonAsync($"{Images}/logo/previous", new { version = Version(empty) }, Ct);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        // La versión anterior de la aplicación lee esta columna.
        await ChangePageAsync(tenantId, page =>
        {
            Assert.NotNull(page.LogoBytes);
            Assert.Equal("image/png", page.LogoContentType);
            return Result.Success();
        });
    }

    [Fact]
    public async Task An_old_logo_that_cannot_be_read_anymore_can_still_be_removed()
    {
        using var owner = Client();
        var tenantId = await SignInAsync(owner);
        await ChangePageAsync(tenantId, page => page.SetLogo([137, 80, 78, 71, 13, 10, 26, 10, 1], "image/png"));
        using (var removed = await owner.DeleteAsync($"{Images}/logo?version=0", Ct)) Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        var logo = await LogoAsync(owner);
        Assert.Equal(JsonValueKind.Null, logo.GetProperty("current").ValueKind);
        Assert.Equal(JsonValueKind.Null, logo.GetProperty("previous").ValueKind);
        // Quitar otra vez no suma versión ni auditoría.
        using var again = await owner.DeleteAsync($"{Images}/logo?version={Version(logo)}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(Version(logo), Version(await LogoAsync(owner)));
    }

    private HttpClient Client() => factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private async Task<Guid> SignInAsync(HttpClient client)
    {
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var id = await OrganizationJourney.StageAsync(factory, owner, "Marca de prueba", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, id);
        return id;
    }

    private async Task<OrganizationLetterhead> LetterheadAsync(Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<OrganizationLetterheadBuilder>().BuildAsync(Ct);
    }

    private async Task<EmailMessage> DispatchAsync(Guid tenantId, EmailMessage message)
    {
        var transport = new CapturingTransport();
        var sender = new EmailChannelSender(transport, tenantRunner: factory.Services.GetRequiredService<TenantJobRunner>());
        Assert.True((await sender.SendWithReceiptAsync(JsonSerializer.Serialize(message), tenantId, Ct)).IsAccepted);
        return transport.Sent!;
    }

    private async Task ChangePageAsync(Guid tenantId, Func<PublicPage, Result> change)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var pages = services.GetRequiredService<IPublicPageRepository>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            if (await pages.FindAsync(ct) is { } page) return change(page);
            page = PublicPage.Create();
            Assert.True(page.UpdateContent("Página vieja", null, null, null, null, null).IsSuccess);
            pages.Add(page);
            return change(page);
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private static async Task<JsonElement> LogoAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/organization/brand", Ct)).GetProperty("logo");

    private static async Task<JsonElement> UploadAsync(HttpClient client, string kind, byte[] bytes, uint version)
    {
        var response = await SendAsync(client, kind, bytes, version);
        // El lugar de la subida anterior se libera un instante después de responder.
        for (var attempt = 0; attempt < 20 && response.StatusCode == HttpStatusCode.TooManyRequests; attempt++)
        {
            response.Dispose();
            await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
            response = await SendAsync(client, kind, bytes, version);
        }

        using var saved = response;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string kind, byte[] bytes, uint version)
    {
        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(bytes), "file", "imagen.png" },
            { new StringContent(version.ToString(System.Globalization.CultureInfo.InvariantCulture)), "version" },
        };
        return await client.PutAsync($"{Images}/{kind}", form, Ct);
    }

    private static uint Version(JsonElement image) => image.GetProperty("version").GetUInt32();

    private static Guid Key(JsonElement image, string slot) => image.GetProperty(slot).GetProperty("key").GetGuid();

    private static byte[] Png(int width, int height, SKColor color)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(color);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private sealed class CapturingTransport : IEmailTransport
    {
        internal EmailMessage? Sent { get; private set; }

        public Task<EmailSendOutcome> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Sent = message;
            return Task.FromResult(EmailSendOutcome.Sent);
        }
    }
}
