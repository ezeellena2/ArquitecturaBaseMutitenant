using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppFlowOutboundPayloadTests
{
    private static readonly DateTime ExpiryUtc = new(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void BuildPayload_with_meta_flow_id_and_non_empty_data_serializes_flow_interactive_and_redacts_to_string()
    {
        var flow = new WhatsAppOutboundFlow(
            FlowId: "9988776655",
            FlowName: "Visita a cliente · v2 · ab63a1f9",
            FlowToken: "secret_flow_token_value_1234567890",
            FlowCta: "Abrir formulario",
            Screen: WhatsAppFlowLimits.ScreenId,
            DataJson: """{"sys_yes_no":[{"id":"true","title":"Sí"},{"id":"false","title":"No"}]}""");

        var outbound = new WhatsAppOutboundMessage(
            PhoneNumberId: "1020304050",
            To: "+5491155554321",
            TemplateName: string.Empty,
            Language: string.Empty,
            BodyParameters: [],
            Body: "Completá el formulario «Visita a cliente».",
            ReplyExpiresAtUtc: ExpiryUtc,
            ChannelId: Guid.NewGuid(),
            Flow: flow);

        Assert.Equal(WhatsAppMessageKind.Interactive, outbound.Kind);
        Assert.DoesNotContain("secret_flow_token_value_1234567890", outbound.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret_flow_token_value_1234567890", flow.ToString(), StringComparison.Ordinal);

        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(WhatsAppCloudClient.BuildPayload(outbound)));
        var root = doc.RootElement;
        Assert.Equal("whatsapp", root.GetProperty("messaging_product").GetString());
        Assert.Equal("5491155554321", root.GetProperty("to").GetString());
        Assert.Equal("interactive", root.GetProperty("type").GetString());

        var interactive = root.GetProperty("interactive");
        Assert.Equal("flow", interactive.GetProperty("type").GetString());
        Assert.Equal("Completá el formulario «Visita a cliente».", interactive.GetProperty("body").GetProperty("text").GetString());

        var action = interactive.GetProperty("action");
        Assert.Equal("flow", action.GetProperty("name").GetString());
        var parameters = action.GetProperty("parameters");
        Assert.Equal("3", parameters.GetProperty("flow_message_version").GetString());
        Assert.Equal("9988776655", parameters.GetProperty("flow_id").GetString());
        Assert.False(parameters.TryGetProperty("flow_name", out _));
        Assert.Equal("secret_flow_token_value_1234567890", parameters.GetProperty("flow_token").GetString());
        Assert.Equal("Abrir formulario", parameters.GetProperty("flow_cta").GetString());
        Assert.Equal("navigate", parameters.GetProperty("flow_action").GetString());

        var actionPayload = parameters.GetProperty("flow_action_payload");
        Assert.Equal("FORM", actionPayload.GetProperty("screen").GetString());
        Assert.Equal(2, actionPayload.GetProperty("data").GetProperty("sys_yes_no").GetArrayLength());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    public void BuildPayload_without_meta_flow_id_uses_flow_name_and_omits_empty_data(string? emptyDataJson)
    {
        var flow = new WhatsAppOutboundFlow(
            FlowId: null,
            FlowName: "Visita a cliente · v2 · ab63a1f9",
            FlowToken: "token_without_flow_id_1234567890",
            FlowCta: "Open form",
            Screen: WhatsAppFlowLimits.ScreenId,
            DataJson: emptyDataJson);

        var outbound = new WhatsAppOutboundMessage(
            PhoneNumberId: "1020304050",
            To: "+5491155554321",
            TemplateName: string.Empty,
            Language: string.Empty,
            BodyParameters: [],
            Body: "Complete the form “Visita a cliente”.",
            ReplyExpiresAtUtc: ExpiryUtc,
            ChannelId: Guid.NewGuid(),
            Flow: flow);

        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(WhatsAppCloudClient.BuildPayload(outbound, argentinaWithoutNine: true)));
        var root = doc.RootElement;
        Assert.Equal("541155554321", root.GetProperty("to").GetString());

        var parameters = root.GetProperty("interactive").GetProperty("action").GetProperty("parameters");
        Assert.False(parameters.TryGetProperty("flow_id", out _));
        Assert.Equal("Visita a cliente · v2 · ab63a1f9", parameters.GetProperty("flow_name").GetString());
        Assert.Equal("Open form", parameters.GetProperty("flow_cta").GetString());

        var actionPayload = parameters.GetProperty("flow_action_payload");
        Assert.Equal("FORM", actionPayload.GetProperty("screen").GetString());
        Assert.False(actionPayload.TryGetProperty("data", out _));
    }
}
