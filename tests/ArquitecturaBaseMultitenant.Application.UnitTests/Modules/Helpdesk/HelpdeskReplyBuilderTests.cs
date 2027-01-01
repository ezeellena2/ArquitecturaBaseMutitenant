using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>B15. Consultar las respuestas no equivale a entrar al hilo ni a confirmar sus novedades.</summary>
public sealed class HelpdeskReplyBuilderTests
{
    private readonly HelpdeskAccessFixture actor = new();
    private readonly Guid id = Guid.CreateVersion7();
    private readonly DateTime nowUtc = new(2026, 12, 30, 10, 30, 0, DateTimeKind.Utc);
    private readonly List<HelpdeskMessageRow> rows = [];
    private HelpdeskThreadScopeRow scope;
    private int loads;

    public HelpdeskReplyBuilderTests()
    {
        scope = new(new(actor.TenantId, actor.UserId, actor.PeriodId, HelpdeskVisibility.Private,
            HelpdeskRequestStatus.Resolved), 7, true);
    }

    [Fact]
    public void Request_id_is_the_only_input_and_reply_text_is_external()
    {
        var read = HelpdeskReplyBuilder.Read;
        Assert.Equal("my_helpdesk_messages", read.Key);
        Assert.Equal(1, read.Version);
        Assert.Equal(Access.Business, read.Access);
        Assert.Equal(HelpdeskFeature.Key, read.Module);
        Assert.Equal(Permissions.Helpdesk.Request, Assert.Single(read.Permissions));
        Assert.True(read.Exposure.Allows(CapabilityChannel.Assistant, read.Access));
        Assert.False(read.Exposure.Allows(CapabilityChannel.Mcp, read.Access));
        Assert.True(read.Exposure.Allows(CapabilityChannel.WhatsApp, read.Access));
        Assert.False(read.Exposure.Allows(CapabilityChannel.WhatsApp, Access.Consumer));
        Assert.Equal("items[].text", Assert.Single(read.ExternalText));
        Assert.True(CapabilityArguments.IsValid(JsonSerializer.SerializeToElement(new { id }), read.Parameters));
        Assert.False(CapabilityArguments.IsValid(JsonSerializer.SerializeToElement(new { id, userId = actor.UserId }), read.Parameters));
        Assert.False(CapabilityArguments.IsValid(JsonSerializer.SerializeToElement(new { }), read.Parameters));
    }

    [Fact]
    public async Task Own_private_request_returns_at_most_five_dated_replies_and_a_link_without_receipt()
    {
        for (int i = 6; i > 0; i--) rows.Add(Reply(i));
        var data = (await ReadAsync()).Value;
        var view = JsonSerializer.SerializeToElement(data.AssistantProjection!.Data, JsonSerializerOptions.Web);
        Assert.Equal(["items", "url"], view.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(ReturnUrls.Request(id), view.GetProperty("url").GetString());
        var items = view.GetProperty("items");
        Assert.Equal(5, items.GetArrayLength());
        Assert.Equal("Respuesta 6", items[0].GetProperty("text").GetString());
        Assert.Equal("Respuesta 2", items[4].GetProperty("text").GetString());
        Assert.Equal(nowUtc.AddMinutes(6), items[0].GetProperty("createdAtUtc").GetDateTime());
        Assert.Equal(nowUtc.AddMinutes(7), items[0].GetProperty("editedAtUtc").GetDateTime());
        Assert.Equal(["createdAtUtc", "editedAtUtc", "text"], items[0].EnumerateObject().Select(p => p.Name).Order());
        Assert.DoesNotContain("interno", JsonSerializer.Serialize(data, data.GetType(), JsonSerializerOptions.Web));
        Assert.Equal(1, loads);
    }

    [Fact]
    public async Task Customer_pending_and_withdrawn_messages_are_never_an_answer()
    {
        var reply = Reply(1);
        rows.Add(new(actor.UserId, reply.Item with { FromSupport = false }));
        rows.Add(new(null, reply.Item with { DeliveryState = HelpdeskDeliveryState.Pending }));
        rows.Add(new(null, reply.Item with { Text = null! }));
        var view = (await ReadAsync()).Value.AssistantProjection!.Data;
        Assert.Empty(JsonSerializer.SerializeToElement(view, JsonSerializerOptions.Web).GetProperty("items").EnumerateArray());
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("shared")]
    [InlineData("period")]
    [InlineData("tenant")]
    [InlineData("credential")]
    [InlineData("readall")]
    public async Task Visibility_is_not_ownership_and_never_loads_foreign_text(string change)
    {
        actor.Granted = [Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll];
        Revoke(change);
        Assert.True((await ReadAsync()).IsFailure);
        Assert.Equal(0, loads);
    }

    [Theory]
    [InlineData("period")]
    [InlineData("module")]
    [InlineData("permission")]
    [InlineData("foreign")]
    [InlineData("revision")]
    [InlineData("participant")]
    [InlineData("account")]
    public async Task Recheck_after_loading_discards_the_entire_result(string change)
    {
        rows.Add(Reply(1));
        Assert.True((await ReadAsync(() => Revoke(change))).IsFailure);
        Assert.Equal(1, loads);
    }

    [Fact]
    public async Task Before_reuse_recheck_includes_dates_text_withdrawal_and_period_even_with_identical_replies()
    {
        var original = Reply(1);
        rows.Add(original);
        var check = (await ReadAsync()).Value.AssistantProjection!.Recheck!;
        Assert.True(check.Matches((await ReadAsync()).Value));
        rows[0] = new(null, original.Item with { EditedAtUtc = nowUtc.AddHours(1) });
        Assert.False(check.Matches((await ReadAsync()).Value));
        rows[0] = new(null, original.Item with { Text = "Cambio" });
        Assert.False(check.Matches((await ReadAsync()).Value));
        rows.Clear();
        Assert.False(check.Matches((await ReadAsync()).Value));
        rows.Add(original);
        actor.PeriodId = Guid.CreateVersion7();
        Assert.True((await ReadAsync()).IsFailure);
        scope = scope with { Scope = scope.Scope with { AuthorPeriodId = actor.PeriodId } };
        Assert.False(check.Matches((await ReadAsync()).Value));
        actor.Enabled = false;
        Assert.True((await ReadAsync()).IsFailure);
    }

    [Theory]
    [InlineData("allowed")]
    [InlineData("private")]
    [InlineData("foreign")]
    [InlineData("member")]
    [InlineData("requestOnly")]
    [InlineData("rotated")]
    [InlineData("revoked")]
    [InlineData("module")]
    [InlineData("revision")]
    [InlineData("withdrawn")]
    public async Task Technical_details_require_the_same_live_credential_and_shared_request(string scenario)
    {
        actor.CredentialId = scenario == "member" ? null : Guid.CreateVersion7();
        actor.Granted = scenario == "requestOnly" ? [Permissions.Helpdesk.Request] : [Permissions.Helpdesk.ReadAll];
        scope = scope with
        {
            Scope = scope.Scope with
            {
                Visibility = scenario == "private" ? HelpdeskVisibility.Private : HelpdeskVisibility.Shared,
                TenantId = scenario == "foreign" ? Guid.CreateVersion7() : actor.TenantId,
            },
            Participates = false,
        };
        rows.Add(Reply(1));
        var result = await ReadAsync(() =>
        {
            if (scenario == "rotated") actor.CredentialId = Guid.CreateVersion7();
            if (scenario == "revoked") actor.Granted = [];
            if (scenario == "module") actor.Enabled = false;
            if (scenario == "revision") scope = scope with { Revision = scope.Revision + 1 };
            if (scenario == "withdrawn") scope = scope with { Scope = scope.Scope with { Status = HelpdeskRequestStatus.Deleted } };
        }, technical: true);

        Assert.Equal(scenario is "private" or "foreign" or "member" or "requestOnly" ? 0 : 1, loads);
        Assert.Equal(scenario == "allowed", result.IsSuccess);
        if (result.IsFailure) return;
        Assert.Null(result.Value.AssistantProjection);
        var page = Assert.IsType<CapabilityValue<HelpdeskReplyPage>>(result.Value).Value;
        Assert.Equal("Respuesta 1", Assert.Single(page.Items).Text);
    }

    private void Revoke(string change)
    {
        switch (change)
        {
            case "period": actor.PeriodId = Guid.CreateVersion7(); break;
            case "module": actor.Enabled = false; break;
            case "participant": scope = scope with { Participates = false }; break;
            case "account": actor.Account = UserStatus.Suspended; break;
            case "permission": actor.Granted = []; break;
            case "readall": actor.Granted = [Permissions.Helpdesk.ReadAll]; break;
            case "credential": actor.CredentialId = Guid.CreateVersion7(); break;
            case "tenant": scope = scope with { Scope = scope.Scope with { TenantId = Guid.CreateVersion7() } }; break;
            case "foreign": scope = scope with { Scope = scope.Scope with { AuthorId = Guid.CreateVersion7() } }; break;
            case "revision": scope = scope with { Revision = scope.Revision + 1 }; break;
            case "shared":
                actor.Granted = [Permissions.Helpdesk.Request];
                scope = scope with
                {
                    Scope = scope.Scope with
                    {
                        AuthorId = Guid.CreateVersion7(),
                        Visibility = HelpdeskVisibility.Shared,
                        Status = HelpdeskRequestStatus.Received
                    }
                };
                break;
            default: throw new ArgumentOutOfRangeException(nameof(change));
        }
    }

    private HelpdeskMessageRow Reply(int index) => new(null, new(Guid.CreateVersion7(), "interno", true,
        $"Respuesta {index}", nowUtc.AddMinutes(index), nowUtc.AddMinutes(index + 1), HelpdeskDeliveryState.Delivered));

    private Task<Result<CapabilityData>> ReadAsync(Action? afterLoad = null, bool technical = false)
    {
        var messages = InterfaceStub.Of<IHelpdeskMessageReader>(new()
        {
            [nameof(IHelpdeskMessageReader.ScopeAsync)] = args =>
            {
                Assert.Equal(id, args[0]);
                return Task.FromResult<HelpdeskThreadScopeRow?>(scope);
            },
        });
        var replies = InterfaceStub.Of<IHelpdeskReplyReader>(new()
        {
            [nameof(IHelpdeskReplyReader.SharedScopeAsync)] = args =>
            {
                Assert.True(technical);
                Assert.Equal(id, args[0]);
                return Task.FromResult<HelpdeskThreadScopeRow?>(scope);
            },
            [nameof(IHelpdeskReplyReader.LatestAsync)] = args =>
            {
                Assert.Equal(id, args[0]);
                Assert.Equal(5, args[1]);
                loads++;
                afterLoad?.Invoke();
                return Task.FromResult<IReadOnlyList<HelpdeskMessageRow>>(rows);
            },
        });
        var builder = new HelpdeskReplyBuilder(actor.Guard, messages, replies);
        var args = new CapabilityArguments(JsonSerializer.SerializeToElement(new { id }));
        var ct = TestContext.Current.CancellationToken;
        return technical ? builder.ForOrganizationAsync(args, ct) : builder.BuildAsync(args, ct);
    }
}
