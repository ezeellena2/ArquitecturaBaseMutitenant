using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>El doble entrega un cuerpo transitorio. Ni una sustitución ni un tamaño falso pueden pasar al receptor.</summary>
public sealed class WhatsAppServiceRequestPhotoTests
{
    [Theory]
    [InlineData("ok")]
    [InlineData("wrong-number")]
    [InlineData("other-id")]
    [InlineData("type")]
    [InlineData("hash")]
    [InlineData("different-body")]
    [InlineData("oversized")]
    [InlineData("short")]
    [InlineData("extra")]
    public async Task A_private_photo_requires_the_exact_media_and_size(string scenario)
    {
        var id = Guid.NewGuid();
        byte[] bytes = [1, 2, 3];
        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        var number = new WhatsAppSendingChannelRow(id, "12345", "account",
            scenario == "wrong-number" ? Guid.NewGuid() : null, WhatsAppNumberStatus.Connected, [1]);
        var channels = InterfaceStub.Of<IWhatsAppChannelReader>(new()
        {
            ["FindSendingAsync"] = _ => Task.FromResult(number),
        });
        var tokens = InterfaceStub.Of<IWhatsAppTokenProtector>(new() { ["TryUnprotect"] = _ => "fake" });
        var calls = 0;
        var client = InterfaceStub.Of<IWhatsAppMediaClient>(new() { ["DownloadAsync"] = args => ReceiveAsync(args) });
        var source = new WhatsAppServiceRequestPhotoSource(new(channels, tokens), client);
        var file = await source.DownloadAsync(id, "img", "image/png", scenario == "hash" ? new string('0', 64) : digest,
            TestContext.Current.CancellationToken);
        Assert.Equal(scenario == "wrong-number" ? 0 : 1, calls);
        if (scenario != "ok") { Assert.Null(file); return; }
        Assert.NotNull(file);
        Assert.Equal(bytes, file.Content);

        async Task<WhatsAppMediaDownloadResult<ServiceRequestPhoto?>> ReceiveAsync(object?[] args)
        {
            calls++;
            Assert.Equal("12345", args[1]);
            var receive = (Func<WhatsAppMediaDownload, CancellationToken, Task<ServiceRequestPhoto?>>)args[3]!;
            using var stream = new MemoryStream(scenario == "different-body" ? [3, 2, 1] : bytes);
            var length = scenario switch { "short" => 4, "extra" => 2, "oversized" => int.MaxValue, _ => 3 };
            var value = await receive(new(scenario == "other-id" ? "other" : "img",
                scenario == "type" ? "image/jpeg" : "image/png", length, digest, stream), (CancellationToken)args[4]!);
            return new(WhatsAppMediaOutcome.Success, value);
        }
    }
}
