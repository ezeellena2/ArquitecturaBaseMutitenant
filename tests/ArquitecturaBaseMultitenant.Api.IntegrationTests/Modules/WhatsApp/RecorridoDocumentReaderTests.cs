using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>La lectura del banco sólo interpreta los originales sintéticos con la autorización vigente en cada paso.</summary>
public sealed class RecorridoDocumentReaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly IHostEnvironment _environment = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
    {
        EnvironmentName = "Testing",
        DisableDefaults = true,
    }).Environment;
    private readonly StructuredDocumentQuestion _field = new(Guid.NewGuid(), StructuredQuestionType.ShortText, "Código de operación", "operationNumber");
    private StructuredDocumentCandidate Form => new(Guid.NewGuid(), Guid.NewGuid(), "Comprobante del recorrido E25 FTR", "Comprobante", [_field]);

    [Theory]
    [InlineData("ftrReceipt", "FTR-7341")]
    [InlineData("e25Receipt", "E25-7341")]
    public async Task Each_receipt_uses_its_own_form_and_requires_authorization_again_for_extraction(string fixture, string expected)
    {
        var reader = new RecorridoDocumentReader(_environment);
        var photo = Form;
        var pdf = Form with { Name = "Comprobante del recorrido E25 1440" };
        var selected = fixture == "ftrReceipt" ? photo : pdf;
        await using var stream = new MemoryStream(await DownloadAsync(fixture));
        var attempts = 0;
        var input = new StructuredDocumentInput(new StructuredDocumentBinary(
            fixture == "ftrReceipt" ? FileMediaTypes.Png : FileMediaTypes.Pdf, stream), [pdf, photo])
        { BeforeProviderAttempt = _ => Task.FromResult(++attempts == 1) };
        var classified = (await reader.ClassifyAsync(input, Ct)).Value;
        Assert.Equal(selected.DefinitionId, Assert.Single(classified.DefinitionIds));
        Assert.Equal(1, attempts);
        var extraction = input with { Content = new StructuredDocumentText(classified.ReadText), Candidates = [selected] };
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ExtractAsync(extraction, Ct));
        Assert.Equal(2, attempts);
        var result = await reader.ExtractAsync(extraction with { BeforeProviderAttempt = _ => Task.FromResult(++attempts == 3) }, Ct);
        Assert.Equal(3, attempts);
        var value = Assert.Single(result.Value.Values).Value;
        Assert.Equal(_field.FieldId, value.FieldId);
        Assert.Equal(expected, value.Text);
    }

    [Fact]
    public async Task The_photo_cannot_be_replaced_or_used_with_a_different_field_or_without_permission()
    {
        var reader = new RecorridoDocumentReader(_environment);
        var bytes = await DownloadAsync("ftrReceipt");
        var form = Form;
        var checkedPermission = false;
        await using var stream = new MemoryStream(bytes);
        var input = new StructuredDocumentInput(new StructuredDocumentBinary(FileMediaTypes.Png, stream), [form]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ClassifyAsync(input, Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ClassifyAsync(input with
        {
            BeforeProviderAttempt = _ =>
            {
                checkedPermission = true;
                return Task.FromResult(false);
            },
        }, Ct));
        Assert.True(checkedPermission);
        Assert.Equal(0, stream.Position);
        var allowed = input with { BeforeProviderAttempt = _ => Task.FromResult(true) };
        var classified = (await reader.ClassifyAsync(allowed, Ct)).Value;
        var extraction = allowed with { Content = new StructuredDocumentText(classified.ReadText) };
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ExtractAsync(extraction with { BeforeProviderAttempt = null }, Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ExtractAsync(extraction with { Candidates = [] }, Ct));
        foreach (var other in new[]
        {
            form with { Name = "Comprobante del recorrido E25 390" },
            form with { Questions = [_field with { Label = "Otro dato" }] },
            form with { Questions = [_field with { Data = "amount" }] },
            form with { Questions = [_field with { Type = StructuredQuestionType.Number }] },
        })
        {
            stream.Position = 0;
            await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ClassifyAsync(allowed with { Candidates = [other] }, Ct));
            await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ExtractAsync(extraction with { Candidates = [other] }, Ct));
        }
        var modified = bytes.ToArray();
        modified[^1] ^= 1;
        foreach (var other in new[] { await DownloadAsync("photo"), bytes[..^1], modified, [.. bytes, (byte)1] })
        {
            await using var changed = new MemoryStream(other);
            var replaced = allowed with { Content = new StructuredDocumentBinary(FileMediaTypes.Png, changed) };
            await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ClassifyAsync(replaced, Ct));
        }
    }

    [Fact]
    public async Task An_unknown_pdf_stays_unclassified_even_with_the_photo_form()
    {
        var reader = new RecorridoDocumentReader(_environment);
        await using var stream = new MemoryStream(await DownloadAsync("e25Unknown"));
        var result = await reader.ClassifyAsync(new(new StructuredDocumentBinary(FileMediaTypes.Pdf, stream), [Form])
        { BeforeProviderAttempt = _ => Task.FromResult(true) }, Ct);
        Assert.Empty(result.Value.DefinitionIds);
        Assert.Equal(RecorridoDocumentReader.UnknownTitle, result.Value.ReadText);
    }

    private async Task<byte[]> DownloadAsync(string fixture)
    {
        const string number = WhatsAppBrowserControl.OrganizationNumberPrefix + "foto-ftr-7341";
        var media = new RecorridoWhatsAppMediaClient(_environment);
        var staged = media.Stage(number, fixture);
        if (fixture == "ftrReceipt") Assert.Equal("comprobante-ftr.png", staged.FileName);
        var result = await media.DownloadAsync(staged.Id, number, WhatsAppBrowserControl.OrganizationToken, async (body, token) =>
        {
            await using var buffer = new MemoryStream();
            await body.Content.CopyToAsync(buffer, token);
            return buffer.ToArray();
        }, Ct);
        Assert.Equal(WhatsAppMediaOutcome.Success, result.Outcome);
        return Assert.IsType<byte[]>(result.Value);
    }
}
