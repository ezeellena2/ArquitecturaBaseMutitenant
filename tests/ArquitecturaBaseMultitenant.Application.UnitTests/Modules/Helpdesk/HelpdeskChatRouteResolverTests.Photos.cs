using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>El permiso sobre el teléfono no autoriza a descargar una foto de otro borrador.</summary>
public sealed partial class HelpdeskChatRouteResolverTests
{
    [Theory]
    [InlineData("valid", 1)]
    [InlineData("other-chat", 0)]
    [InlineData("other-draft", 0)]
    [InlineData("other-photo", 0)]
    [InlineData("unconfirmed", 0)]
    [InlineData("renewed", 0)]
    [InlineData("expired", 1)]
    [InlineData("replaced", 1)]
    [InlineData("withdrawn", 1)]
    public async Task Only_the_current_confirmed_photo_can_be_opened(string change, int expectedCalls)
    {
        var reader = Reader(() => Original);
        var now = _clock.GetUtcNow().UtcDateTime;
        var draft = new HelpdeskChatDraft(Guid.NewGuid(), _channel, _chat, _member.UserId, _method, now,
            now.AddHours(1), change == "unconfirmed" ? HelpdeskChatStep.Review : HelpdeskChatStep.Confirmed)
        {
            Organization = new(_member.TenantId, _member.PeriodId, "Grupo Delta"),
            Photos = [new("photo", "image/png", null)],
        };
        var protector = InterfaceStub.Of<IPayloadProtector>(new()
        {
            ["Protect"] = args => args[0],
            ["TryUnprotect"] = args => args[0],
        });
        var message = Guid.NewGuid();
        HelpdeskChatCheckpoint? saved = new(message, HelpdeskChatPolicy.Seal(protector, message, draft));
        var drafts = InterfaceStub.Of<IHelpdeskChatRepository>(new() { ["ReadAsync"] = _ => Task.FromResult(saved) });
        var calls = 0;
        var source = InterfaceStub.Of<IServiceRequestPhotoSource>(new()
        {
            ["DownloadAsync"] = args =>
            {
                calls++;
                Assert.Equal(_channel, args[0]);
                Assert.Equal("photo", args[1]);
                if (change == "expired") _clock.Advance(TimeSpan.FromHours(1));
                if (change == "replaced") saved = null;
                if (change == "withdrawn") _member.Granted = [];
                return Task.FromResult<ServiceRequestPhoto?>(new("image/png", new string('A', 64), [1, 2]));
            },
        });
        if (change == "renewed") _member.PeriodId = Guid.NewGuid();
        var channel = new HelpdeskChatChannelResolver(reader, [source], drafts, protector, _clock, new(true, false));
        var file = await channel.FindPhotoAsync(_channel, change == "other-chat" ? Guid.NewGuid() : _chat,
            change == "other-draft" ? Guid.NewGuid() : draft.Id, change == "other-photo" ? "foreign" : "photo", Ct);
        Assert.Equal(expectedCalls, calls);
        if (change != "valid") { Assert.Null(file); return; }
        Assert.NotNull(file);
        Assert.Equal("files[]", file.Capture.PartName);
        using var content = file.Capture.OpenRead();
        Assert.Equal(2, content.Length);
        Assert.False(content.CanWrite);
    }
}
