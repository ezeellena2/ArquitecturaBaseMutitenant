using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Export;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

[Collection(ApiTestGroup.Name)]
public sealed class AssistantExportTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Pdf_is_unicode_paginated_and_markdown_is_utf8_without_original_bytes()
    {
        var now = new DateTime(2026, 10, 12, 12, 0, 0, DateTimeKind.Utc);
        var conversation = new AssistantConversationSummaryResponse(Guid.NewGuid(), "Información del árbol y Ñandú", false, 1, now, now);
        var messages = Enumerable.Range(0, 100).Select(index => new AssistantMessageResponse(Guid.NewGuid(), AssistantMessageRole.Assistant,
            "Información del árbol y Ñandú: " + new string('á', 100), AssistantMessageStatus.Complete, now.AddMinutes(index), 1, [], [], null)).ToArray();
        var renderer = new AssistantExportRenderer();
        var markdown = renderer.Render(conversation, messages, AssistantExportFormat.Markdown);
        using (markdown.Content)
        using (var reader = new StreamReader(markdown.Content)) Assert.Contains("Información del árbol y Ñandú", reader.ReadToEnd());
        var pdf = renderer.Render(conversation, messages, AssistantExportFormat.Pdf);
        using (pdf.Content)
        {
            Assert.Equal("application/pdf", pdf.MediaType);
            Assert.Equal("conversation.pdf", pdf.FileName);
            Assert.Equal(0L, pdf.Content.Position);
            using var parsed = PdfReader.Open(pdf.Content, PdfDocumentOpenMode.Import);
            Assert.Equal(conversation.Title, parsed.Info.Title);
            Assert.True(parsed.PageCount > 1);
            Assert.InRange(parsed.Pages[0].Width.Point, 595d, 596d);
            Assert.InRange(parsed.Pages[0].Height.Point, 841d, 843d);
            Assert.Contains(parsed.Internals.GetAllObjects().OfType<PdfDictionary>(),
                dictionary => dictionary.Elements.ContainsKey("/FontFile2"));
        }

        var license = Path.Combine(AppContext.BaseDirectory, "Pdf", "Fonts", "LICENSE.txt");
        Assert.Contains("Copyright 2018 The Noto Project Authors", File.ReadAllText(license), StringComparison.Ordinal);
    }

    [Fact]
    public void Markdown_export_neutralizes_links_images_backticks_and_html_in_message_text()
    {
        var now = new DateTime(2026, 10, 12, 12, 0, 0, DateTimeKind.Utc);
        var conversation = new AssistantConversationSummaryResponse(Guid.NewGuid(), "Título ![x](https://example.test/t.png)", false, 1, now, now);
        var body = "Ver [sitio](https://example.test/link), ![pixel](https://example.test/p.png), \\[truco](https://example.test/b), `code` y <img src=\"x\">";
        var messages = new[]
        {
            new AssistantMessageResponse(Guid.NewGuid(), AssistantMessageRole.Assistant, body, AssistantMessageStatus.Complete, now, 1,
                [new AssistantAttachmentSummaryResponse(Guid.NewGuid(), "nota_[a](https://example.test).pdf", "application/pdf", 12, 1)], [], null),
        };
        var rendered = new AssistantExportRenderer().Render(conversation, messages, AssistantExportFormat.Markdown);
        string markdown;
        using (rendered.Content)
        using (var reader = new StreamReader(rendered.Content)) markdown = reader.ReadToEnd();

        Assert.Contains(@"\!\[pixel\]\(https://example.test/p.png\)", markdown, StringComparison.Ordinal);
        Assert.Contains(@"\[sitio\]\(https://example.test/link\)", markdown, StringComparison.Ordinal);
        Assert.Contains(@"\\\[truco\]\(https://example.test/b\)", markdown, StringComparison.Ordinal);
        Assert.Contains(@"\`code\`", markdown, StringComparison.Ordinal);
        Assert.Contains("&lt;img src=\"x\"&gt;", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("![", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("](", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("<img", markdown, StringComparison.Ordinal);
    }

    /// <summary>Cada grupo lleva su marca, el nombre largo no queda por la mitad y el mismo texto en los dos es de la baja.</summary>
    [Fact]
    public void A_deleted_account_and_an_invited_person_are_covered_with_their_own_mark()
    {
        var now = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
        var conversation = new AssistantConversationSummaryResponse(Guid.NewGuid(), "Lo de ana.gomez@example.test", false, 1, now, now);
        AssistantMessageResponse[] messages =
        [
            new(Guid.NewGuid(), AssistantMessageRole.Assistant, "Ana administra. Ana Gómez espera desde ana.gomez@example.test. Leo Paz ya no está. Anabel sigue.",
                AssistantMessageStatus.Complete, now, 1, [], [], null),
        ];
        var redaction = new AssistantExportRedaction(["Ana", "Leo Paz"], ["Ana Gómez", "ana.gomez@example.test", "leo paz"]);

        var rendered = new AssistantExportRenderer().Render(conversation, messages, AssistantExportFormat.Markdown, redaction);
        using var reader = new StreamReader(rendered.Content);
        var markdown = reader.ReadToEnd();

        Assert.Contains("# Lo de [Persona invitada]", markdown, StringComparison.Ordinal);
        Assert.Contains("[Cuenta borrada] administra. [Persona invitada] espera desde [Persona invitada]. [Cuenta borrada] ya no está. Anabel sigue.",
            markdown, StringComparison.Ordinal);
        // Sin una cuenta borrada, el aviso de arriba no va.
        Assert.DoesNotContain("datos de una cuenta borrada", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_reads_only_owned_history_without_provider_or_quota_and_is_a_private_download()
    {
        using var client = AssistantTestData.Client(factory);
        await AccountJourney.RegisterAsync(factory, client, Ct);
        await AssistantTestData.PersonalAsync(factory, true);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client);
        using var quick = await AssistantDurableConversationTests.PostAsync(client, "/api/me/assistant/quick/my_signin", "{}", Guid.NewGuid());
        Assert.Equal(HttpStatusCode.OK, quick.StatusCode);
        using var body = JsonDocument.Parse(await quick.Content.ReadAsStringAsync(Ct));
        var id = body.RootElement.GetProperty("conversation").GetProperty("id").GetGuid();
        foreach (var format in new[] { "markdown", "pdf" })
        {
            using var result = await client.GetAsync($"/api/me/assistant/conversations/{id}/export?format={format}", Ct);
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            Assert.True(result.Headers.CacheControl!.NoStore);
            Assert.Equal("attachment", result.Content.Headers.ContentDisposition!.DispositionType);
            Assert.NotEmpty(await result.Content.ReadAsByteArrayAsync(Ct));
        }
        using var other = AssistantTestData.Client(factory);
        await AccountJourney.RegisterAsync(factory, other, Ct);
        await AssistantExecutionActorTests.AcceptNoticeAsync(other);
        using var foreign = await other.GetAsync($"/api/me/assistant/conversations/{id}/export?format=pdf", Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
    }
}
