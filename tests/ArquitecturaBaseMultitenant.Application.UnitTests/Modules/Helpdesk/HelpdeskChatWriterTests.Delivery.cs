using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>El recorrido debe llegar al transporte de WhatsApp con cada texto, opción y foto permitidos.</summary>
public sealed partial class HelpdeskChatWriterTests
{
    [Theory]
    [InlineData(1024)]
    [InlineData(1025)]
    [InlineData(4000)]
    public async Task Complete_review_reaches_transport_before_sending_the_original_description(int length)
    {
        var text = string.Concat(Enumerable.Repeat("🧉", length / 2)) + (length % 2 == 1 ? "Z" : "");
        var photos = await PhotosAsync(text);
        var review = await TapAsync(photos, "Revisar pedido");
        var seen = 0;
        for (var page = 0; page < 12; page++)
        {
            Assert.DoesNotContain('\uFFFD', review.Text);
            var part = string.Concat(review.Text.EnumerateRunes().Where(r => r.Value is 0x1F9C9 or 'Z'));
            Assert.NotEmpty(part);
            Assert.Equal(text.Substring(seen, part.Length), part);
            seen += part.Length;
            if (!review.Options.Values.Contains("Siguiente")) break;
            Assert.DoesNotContain("Enviar", review.Options.Values);
            Assert.Empty(_orders);
            review = await TapAsync(review, "Siguiente");
        }
        Assert.Equal(length, seen);
        var change = await TapAsync(review, "Cambiar algo");
        Assert.Contains("Fotos", change.Options.Values);
        review = await TapAsync(await TapAsync(change, "Fotos"), "Revisar pedido");
        for (var page = 0; page < 12 && review.Options.Values.Contains("Siguiente"); page++)
            review = await TapAsync(review, "Siguiente");
        await TapAsync(review, "Enviar");
        Assert.Equal(text, Assert.Single(_orders.Values).Request.Description);
    }

    [Theory]
    [InlineData(24, 2)]
    [InlineData(25, 2)]
    [InlineData(24, 10)]
    [InlineData(24, 11)]
    [InlineData(120, 23)]
    public async Task Every_organization_is_reachable_even_with_a_shared_prefix(int length, int count)
    {
        var names = Enumerable.Range(1, count).Select(i => new string('R', length - 2) + i.ToString("D2",
            System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var organizations = names.Select(name => new HelpdeskChatOrganization(Guid.NewGuid(), Guid.NewGuid(), name)).ToArray();
        _account = _account! with { Organizations = organizations };
        var menu = await DeliverAsync(Message(start: true));
        var seen = new HashSet<string>();
        for (var page = 0; page < count; page++)
        {
            var rows = menu.Options.Values.Where(t => t is not ("Siguiente" or "Anterior")).ToArray();
            Assert.NotEmpty(rows);
            var listed = names.Where(n => rows.Contains(n) || menu.Text.Contains(n, StringComparison.Ordinal)).ToArray();
            Assert.Equal(rows.Length, listed.Length);
            Assert.All(listed, name => Assert.True(seen.Add(name)));
            if (!menu.Options.Values.Contains("Siguiente"))
            {
                Assert.Equal(count, seen.Count);
                var selected = await TapAsync(menu, rows[^1]);
                Assert.Contains(listed[^1], selected.Text);
                return;
            }
            menu = await TapAsync(menu, "Siguiente");
        }
        Assert.Fail("La lista nunca llegó al último destino.");
    }

    [Fact]
    public async Task Same_names_have_distinct_choices_and_only_the_chosen_membership_receives_the_order()
    {
        _account = _account! with { Organizations = [_first, _second with { Name = _first.Name }] };
        var menu = await DeliverAsync(Message(start: true));
        Assert.Equal(2, menu.Options.Count);
        var type = await TapAsync(menu, menu.Options.Values.Last());
        await TapAsync(type, "Un problema");
        var photos = await TapAsync(await DeliverAsync(Message(text: "Consulta ficticia")), "Privado");
        await TapAsync(await TapAsync(photos, "Revisar pedido"), "Enviar");
        Assert.Equal(_second.PeriodId, Assert.Single(_orders.Values).Organization.PeriodId);
    }

    [Fact]
    public async Task At_the_limit_a_wrong_photo_can_be_removed_and_replaced_before_submission()
    {
        var photos = await PhotosAsync("Descripción original");
        for (var i = 1; i <= 5; i++) photos = await DeliverAsync(Message(photo: $"img{i}"));
        var change = await TapAsync(await TapAsync(photos, "Revisar pedido"), "Cambiar algo");
        var edit = await TapAsync(change, "Fotos");
        await TapAsync(edit, "Quitar foto 2");
        var replaced = await DeliverAsync(Message(photo: "nueva"));
        await TapAsync(await TapAsync(replaced, "Revisar pedido"), "Enviar");
        var order = Assert.Single(_orders.Values);
        Assert.Equal("Descripción original", order.Request.Description);
        Assert.Equal(["img1", "img3", "img4", "img5", "nueva"], order.Photos.Select(p => p.MediaId));
    }

    [Fact]
    public async Task Changing_language_and_going_back_cannot_skip_text_or_reuse_a_previous_choice()
    {
        _language = "en";
        var type = await DeliverAsync(Message(start: true));
        await TapAsync(type, "A problem");
        var description = string.Concat(Enumerable.Repeat("🧉", 2000));
        await TapAsync(await DeliverAsync(Message(text: description)), "Private");
        var photos = await DeliverAsync(Message(photo: "wrong"));
        var first = await TapAsync(photos, "Review request");
        Assert.DoesNotContain("Send", first.Options.Values);
        var second = await TapAsync(first, "Next");
        _language = "es";
        var back = await TapAsync(second, "Previous");
        Assert.Contains("Siguiente", back.Options.Values);
        Assert.Equal(CountMates(first), CountMates(back));
        var pending = _pending.Count;
        Assert.True(await Writer().TryAcceptAsync(Message(token: Option(first, "Next")), Ct));
        Assert.Equal(pending, _pending.Count);
        _language = "en";
        var review = await TapAsync(back, "Siguiente");
        var seen = CountMates(back) + CountMates(review);
        for (var page = 0; page < 12 && review.Options.Values.Contains("Next"); page++)
        {
            Assert.DoesNotContain("Send", review.Options.Values);
            review = await TapAsync(review, "Next");
            seen += CountMates(review);
        }
        Assert.Equal(2000, seen);
        var edit = await TapAsync(await TapAsync(review, "Change something"), "Photos");
        Assert.Contains("Review request", (await TapAsync(edit, "Remove photo 1")).Options.Values);
        Assert.Empty(_orders);

        static int CountMates(HelpdeskChatReply page) => page.Text.EnumerateRunes().Count(r => r.Value == 0x1F9C9);
    }

    [Fact]
    public async Task Homonyms_keep_the_visible_subdomain_until_confirmation_and_do_not_disclose_identifiers()
    {
        var first = _first with { Slug = "norte" };
        var other = _second with { Name = "GRUPO DELTA", Slug = "sur" };
        _account = _account! with { Organizations = [first, other] };
        var menu = await DeliverAsync(Message(start: true));
        Assert.Contains("Grupo Delta (norte)", menu.Text);
        Assert.Contains("GRUPO DELTA (sur)", menu.Text);
        Assert.DoesNotContain(other.TenantId.ToString(), menu.Text);
        var selected = await TapAsync(menu, Assert.Single(menu.Options.Values, title => title.StartsWith("2 · ", StringComparison.Ordinal)));
        Assert.Contains("GRUPO DELTA (sur)", selected.Text);
        await TapAsync(selected, "Un problema");
        var photos = await TapAsync(await DeliverAsync(Message(text: "Prueba privada")), "Privado");
        var review = await TapAsync(photos, "Revisar pedido");
        Assert.Contains("GRUPO DELTA (sur)", review.Text);
        Assert.Contains("GRUPO DELTA (sur)", (await TapAsync(review, "Enviar")).Text);
        Assert.Equal(other, Assert.Single(_orders.Values).Organization);
    }

    [Theory]
    [InlineData(1024)]
    [InlineData(1025)]
    public async Task Paging_counts_the_translated_labels_in_the_body_budget(int bodySize)
    {
        // Medí los rótulos reales, incluidos los saltos de línea de los recursos compilados en cada sistema.
        var culture = CultureInfo.GetCultureInfo("es");
        var labels = DisplayFormatter.FormatResource(HelpdeskTexts.Get("Chat.Summary", culture), culture,
            _first.Name, HelpdeskTexts.Get("Chat.Problem", culture), string.Empty, HelpdeskTexts.Get("Chat.Private", culture), 0);
        var message = new string('x', bodySize - labels.Length);
        var review = await TapAsync(await PhotosAsync(message), "Revisar pedido");
        if (bodySize == 1024)
        {
            Assert.Equal(bodySize, review.Text.Length);
            Assert.Contains("Enviar", review.Options.Values);
            Assert.Contains(message, review.Text);
        }
        else
        {
            Assert.DoesNotContain("Enviar", review.Options.Values);
            var end = await TapAsync(review, "Siguiente");
            Assert.Contains("Enviar", end.Options.Values);
            Assert.Equal(message.Length, review.Text.Count(c => c == 'x') + end.Text.Count(c => c == 'x'));
        }
    }

    [Fact]
    public async Task Removed_membership_on_a_later_organization_page_cannot_be_selected()
    {
        var others = Enumerable.Range(1, 11).Select(index =>
            new HelpdeskChatOrganization(Guid.NewGuid(), Guid.NewGuid(), $"Norte {index}")).ToArray();
        _account = _account! with { Organizations = others };
        var second = await TapAsync(await DeliverAsync(Message(start: true)), "Siguiente");
        var button = Option(second, "Norte 11");
        _account = _account with { Organizations = others[..^1] };
        var count = _pending.Count;
        Assert.True(await Writer().TryAcceptAsync(Message(token: button), Ct));
        Assert.Equal(count, _pending.Count);
        Assert.Empty(_orders);
    }

    private string _language = "es";

    private async Task<HelpdeskChatReply> PhotosAsync(string description)
    {
        await TapAsync(await DeliverAsync(Message(start: true)), "Un problema");
        return await TapAsync(await DeliverAsync(Message(text: description)), "Privado");
    }

    private Task<HelpdeskChatReply> TapAsync(HelpdeskChatReply reply, string label) =>
        DeliverAsync(Message(token: Option(reply, label)));

    private async Task<HelpdeskChatReply> DeliverAsync(ServiceRequestInput input)
    {
        var count = _pending.Count;
        Assert.True(await Writer().TryAcceptAsync(input, Ct));
        Assert.Equal(count + 1, _pending.Count);
        var pending = _pending[^1];
        var key = new ServiceRequestReplyKey(_chat, input.MessageId);
        var now = _clock.GetUtcNow().UtcDateTime;
        var contact = new ServiceRequestContact(_channel, input.UserId, input.MethodId, input.VerifiedAtUtc);
        var route = new WhatsAppServiceRequestRouteRow(key, Guid.NewGuid(), contact, "1234567", "+5493515550145",
            _language, now, now.AddMinutes(10), Guid.NewGuid(), now.AddMinutes(1));
        var routes = InterfaceStub.Of<IWhatsAppServiceRequestReader>(new()
        {
            ["ReadAsync"] = _ => Task.FromResult(route),
        });
        var sent = new List<WhatsAppOutboundMessage>();
        var transport = InterfaceStub.Of<IChannelReceiptSender>(new()
        {
            ["get_Key"] = _ => "whatsapp",
            ["SendWithReceiptAsync"] = args =>
            {
                var outgoing = JsonSerializer.Deserialize<WhatsAppOutboundMessage>((string)args[0]!)!;
                outgoing.Validate();
                sent.Add(outgoing);
                return Task.FromResult(OutboxDeliveryReceipt.Uncertain("Unknown"));
            },
        });
        var source = new HelpdeskChatReplyBuilder(_repository, _source, _protector, _clock);
        var sender = new WhatsAppServiceRequestSender(routes, [source], transport, _clock);
        await sender.SendWithReceiptAsync(pending.Payload, null, route.OutboxId, route.LeaseId, Ct);
        var message = Assert.Single(sent);
        Assert.InRange(message.Body!.Length, 1, message.ListRows is null ? 4096 : 1024);
        Assert.InRange(message.ListRows?.Count ?? 0, 0, 10);
        var options = (message.ListRows ?? []).ToDictionary(row => row.Id, row => row.Title);
        Assert.Equal(options.Count, options.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(options.Values, label => Assert.InRange(label.Length, 1, 24));
        return new(message.Body, options);
    }
}
