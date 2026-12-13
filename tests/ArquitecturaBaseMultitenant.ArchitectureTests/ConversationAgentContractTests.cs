using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed class ConversationAgentContractTests
{
    private const string Org = "/api/organization";

    [Theory]
    [InlineData("maxReplyLength", AssistantAgentLimits.MinReplyLength, AssistantAgentLimits.MaxReplyLength)]
    [InlineData("maxRepliesPerDay", AssistantAgentLimits.MinCount, AssistantAgentLimits.MaxCount)]
    [InlineData("maxFormOffersPerDay", AssistantAgentLimits.MinCount, AssistantAgentLimits.MaxCount)]
    public void Platform_contract_exposes_the_agent_maximum_ranges(string field, int minimum, int maximum)
    {
        using var contract = ReadContract();
        var fields = contract.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("UpdatePlatformAssistantSettingsHttpRequest").GetProperty("properties");
        var bound = fields.GetProperty(field);
        Assert.Equal(minimum, bound.GetProperty("minimum").GetInt32());
        Assert.Equal(maximum, bound.GetProperty("maximum").GetInt32());
    }

    [Fact]
    public void Testing_keeps_both_permission_checks_and_limits_the_message_batch()
    {
        using var contract = ReadContract();
        var schema = contract.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("TestWhatsAppAgentHttpRequest");
        var messages = schema.GetProperty("properties").GetProperty("messages");
        Assert.Equal(1, messages.GetProperty("minItems").GetInt32());
        Assert.Equal(5, messages.GetProperty("maxItems").GetInt32());
        var paths = contract.RootElement.GetProperty("paths");
        var test = paths.GetProperty(Org + "/whatsapp/assistant/agents/{id}/test").GetProperty("post");
        Assert.Equal("body.inbox", test.GetProperty("x-inbox-permission").GetString());
        Assert.Equal(Permissions.WhatsApp.Manage, Assert.Single(test.GetProperty("x-permissions").EnumerateArray()).GetString());

        foreach (var (inbox, permission) in new[] { ("customers", Permissions.WhatsApp.Customers), ("internal", Permissions.WhatsApp.Internal) })
        {
            var conversation = Org + "/whatsapp/" + inbox + "/conversations/{id}";
            var mode = paths.GetProperty(conversation + "/assistant-mode").GetProperty("post");
            Assert.Equal(new[] { permission, Permissions.WhatsApp.Manage },
                mode.GetProperty("x-permissions").EnumerateArray().Select(item => item.GetString()));
            var send = paths.GetProperty(conversation + "/suggestions/{suggestionId}/send").GetProperty("post");
            Assert.Equal("BufferedJson", send.GetProperty("x-idempotency-mode").GetString());
            Assert.True(send.GetProperty("responses").TryGetProperty("202", out _));
        }
        Assert.False(paths.TryGetProperty("/api/platform/whatsapp/conversations/{id}/assistant-mode", out _));
    }

    [Fact]
    public void Team_assistant_management_keeps_organization_scope_and_the_existing_editor_maximums()
    {
        using var contract = ReadContract();
        var root = contract.RootElement;
        var paths = root.GetProperty("paths");
        const string agent = Org + "/whatsapp/assistant/agent";
        Assert.False(paths.TryGetProperty(agent, out _));
        Assert.False(paths.TryGetProperty(agent + "/test", out _));
        Assert.True(paths.TryGetProperty(agent + "/form-options", out _));

        var list = paths.GetProperty(agent + "s");
        var creation = list.GetProperty("post");
        Assert.Equal("DurableReference", creation.GetProperty("x-idempotency-mode").GetString());
        Assert.True(creation.GetProperty("responses").GetProperty("201").GetProperty("headers").TryGetProperty("Location", out _));
        var assignment = paths.GetProperty(Org + "/whatsapp/teams/{id}/assistant").GetProperty("put");
        Assert.Equal("feature:whatsapp+assistant", assignment.GetProperty("x-module-gate").GetString());
        Assert.Equal(Permissions.WhatsApp.Manage, Assert.Single(assignment.GetProperty("x-permissions").EnumerateArray()).GetString());
        Assert.False(paths.TryGetProperty("/api/platform/whatsapp/teams/{id}/assistant", out _));

        var schemas = root.GetProperty("components").GetProperty("schemas");
        var detail = schemas.GetProperty("WhatsAppAgentDetailResponse").GetProperty("properties");
        Assert.True(detail.TryGetProperty("maximums", out _));
        Assert.True(detail.TryGetProperty("knowledgeVersion", out _));
        var recordOrigin = schemas.GetProperty("FormRecordSentByResponse").GetProperty("properties");
        Assert.True(recordOrigin.TryGetProperty("byAssistant", out _));
        Assert.True(recordOrigin.TryGetProperty("assistantName", out _));
    }

    [Theory]
    [InlineData("", "post", ConversationAgentErrors.NameDuplicateCode)]
    [InlineData("/{id}", "get", ConversationAgentErrors.NotFoundCode)]
    [InlineData("/{id}/deactivation", "post", ConversationAgentErrors.PrimaryRequiredCode)]
    public void Agent_management_exports_localized_module_errors(string suffix, string method, string code)
    {
        using var contract = ReadContract();
        var errors = contract.RootElement.GetProperty("paths").GetProperty(Org + "/whatsapp/assistant/agents" + suffix)
            .GetProperty(method).GetProperty("x-error-codes");
        var error = Assert.Single(errors.EnumerateArray(), item => item.GetProperty("code").GetString() == code);
        foreach (var culture in new[] { "es", "en" })
        {
            var text = error.GetProperty(culture).GetString();
            Assert.False(string.IsNullOrWhiteSpace(text));
            Assert.NotEqual(code, text);
        }
    }

    [Fact]
    public void Suggestion_options_do_not_require_reading_other_forms_and_drafting_a_rule_does_not_write()
    {
        using var contract = ReadContract();
        var paths = contract.RootElement.GetProperty("paths");
        var choices = paths.GetProperty(Org + "/forms/{id}/suggestions/options/forms/{destinationId}/questions").GetProperty("get");
        Assert.Equal(Permissions.Forms.SuggestionsManage, Assert.Single(choices.GetProperty("x-permissions").EnumerateArray()).GetString());
        Assert.Equal("feature:forms", choices.GetProperty("x-module-gate").GetString());
        var rule = paths.GetProperty(Org + "/forms/{id}/rules/proposals").GetProperty("post");
        Assert.Equal("feature:forms+assistant", rule.GetProperty("x-module-gate").GetString());
        Assert.False(rule.TryGetProperty("x-idempotency-mode", out _));
    }

    [Fact]
    public void Form_options_are_scoped_to_whatsapp_management_and_only_expose_choice_metadata()
    {
        using var contract = ReadContract();
        var operation = contract.RootElement.GetProperty("paths").GetProperty(Org + "/whatsapp/assistant/agent/form-options").GetProperty("get");
        Assert.Equal(Permissions.WhatsApp.Manage, Assert.Single(operation.GetProperty("x-permissions").EnumerateArray()).GetString());
        Assert.Equal("feature:whatsapp+assistant", operation.GetProperty("x-module-gate").GetString());
        var parameters = operation.GetProperty("parameters").EnumerateArray().ToDictionary(
            parameter => parameter.GetProperty("name").GetString()!, StringComparer.Ordinal);
        Assert.Equal(new[] { "page", "pageSize", "search" }, parameters.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(PagedRequest.DefaultPage, parameters["page"].GetProperty("schema").GetProperty("default").GetInt32());
        var size = parameters["pageSize"].GetProperty("schema");
        Assert.Equal(PagedRequest.DefaultPageSize, size.GetProperty("default").GetInt32());
        Assert.Equal(PagedRequest.AllowedPageSizes, size.GetProperty("enum").EnumerateArray().Select(value => value.GetInt32()));
        var properties = contract.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("StructuredOfferFormOption")
            .GetProperty("properties");
        Assert.Equal(new[] { "audience", "id", "name" }, properties.EnumerateObject().Select(item => item.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Personal_message_schema_keeps_assistant_actions_transcripts_and_document_details_out()
    {
        using var contract = ReadContract();
        var schemas = contract.RootElement.GetProperty("components").GetProperty("schemas");
        var organization = schemas.GetProperty("WhatsAppChatMessageResponse").GetProperty("properties");
        var personal = schemas.GetProperty("PersonalWhatsAppChatMessageResponse").GetProperty("properties");
        foreach (var field in new[] { "assistantActionId", "transcript", "transcriptionFailed", "sharedContact", "documentAction" })
        {
            Assert.True(organization.TryGetProperty(field, out _), field);
            Assert.False(personal.TryGetProperty(field, out _), field);
        }

        var organizationForm = schemas.GetProperty("WhatsAppChatMessageFormResponse").GetProperty("properties");
        var personalForm = schemas.GetProperty("PersonalWhatsAppChatMessageFormResponse").GetProperty("properties");
        Assert.True(organizationForm.TryGetProperty("documentPrefill", out _));
        Assert.False(personalForm.TryGetProperty("documentPrefill", out _));
    }

    private static JsonDocument ReadContract() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs", "contracts", "openapi.json")));
}
