using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppAgentActionDraftPolicyTests
{
    [Fact]
    public void New_cases_keep_order_and_other_knowledge_sections()
    {
        var existing = new ConversationAgentCase(Guid.NewGuid(), "Horario", "Pide la hora", ConversationCaseAudience.Both,
            ConversationInputKind.Text, new(ConversationActionKind.AnswerFromKnowledge, null, null, null), 0, true);
        var caps = new ConversationAgentInboxLimits(400, 20, 2, null);
        var start = new ConversationAgentConfig(null, [existing], new(caps, caps), 0, null, null);
        var caseId = Guid.NewGuid();
        var faqId = Guid.NewGuid();
        var caseRows = JsonSerializer.SerializeToElement(new[]
        {
            new WhatsAppAgentActionRowsPolicy.RowChange("add", caseId,
                JsonSerializer.Deserialize<JsonElement>("""{"name":"Saludo","when":"Saluda","action":"Ignore"}""")),
        }, JsonSerializerOptions.Web);
        var faqRows = JsonSerializer.SerializeToElement(new[]
        {
            new WhatsAppAgentActionRowsPolicy.RowChange("add", faqId,
                JsonSerializer.Deserialize<JsonElement>("""{"question":"¿Abren el sábado?","answer":"Sí."}""")),
        }, JsonSerializerOptions.Web);
        var proposed = WhatsAppAgentActionDraftPolicy.Apply(start, [
            new("cases", caseRows, caseRows, null), new("faq", faqRows, faqRows, null),
        ]);

        Assert.True(proposed.IsSuccess, proposed.Error.Code);
        Assert.Equal([existing.Id, caseId], proposed.Value.Cases.Select(row => row.Id));
        Assert.Equal([0, 1], proposed.Value.Cases.Select(row => row.Position));
        Assert.Equal(faqId, Assert.Single(proposed.Value.Knowledge!.Faq).Id);
        Assert.Equal(7, proposed.Value.Knowledge.Hours.Days.Count);
        Assert.Equal(start.Limits, proposed.Value.Limits);
    }

    [Theory]
    [InlineData(StructuredFormAudience.Customers, true)]
    [InlineData(StructuredFormAudience.Employees, false)]
    [InlineData(StructuredFormAudience.Both, true)]
    [InlineData(null, false)]
    public async Task A_case_form_is_sealed_and_revalidated_for_its_audience(StructuredFormAudience? offeredAudience, bool allowed)
    {
        var caps = new ConversationAgentInboxLimits(400, 20, 2, null);
        var start = new ConversationAgentConfig(null, [], new(caps, caps), 0, null, null);
        var formId = Guid.NewGuid();
        var rows = JsonSerializer.SerializeToElement(new[]
        {
            new WhatsAppAgentActionRowsPolicy.RowChange("add", Guid.NewGuid(), JsonSerializer.SerializeToElement(new
            {
                name = "Visita", when = "Pide una visita", audience = "Customers", action = "OfferForm", form = formId,
            })),
        }, JsonSerializerOptions.Web);

        var result = WhatsAppAgentActionDraftPolicy.Apply(start, [new("cases", rows, rows, null)]);
        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal(formId, Assert.Single(result.Value.Cases).Action.FormId);

        var forms = new OfferedFormReader(offeredAudience is { } audience ? new(formId, "Visita", audience) : null);
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal(allowed, await ConversationAgentFormAudiencePolicy.ChangedTargetsAreOfferedAsync(forms, result.Value.Cases, [], ct));
        Assert.True(await ConversationAgentFormAudiencePolicy.ChangedTargetsAreOfferedAsync(null, result.Value.Cases, result.Value.Cases, ct));
    }

    [Fact]
    public void A_row_changes_only_its_named_inbox_without_overwriting_other_limits()
    {
        var caps = new ConversationAgentInboxLimits(400, 20, 2, null);
        var start = new ConversationAgentConfig(null, [], new(caps, caps), 0, null, null);
        var field = WhatsAppAgentActionFields.All.Single(field => field.Name == "limits");
        var written = JsonSerializer.Deserialize<JsonElement>("""
            [{ "op": "change", "key": "Internal", "row": { "formOffersPerDay": 1, "reofferDeclined": "AfterDays", "reofferDeclinedAfterDays": 3 } }]
            """);
        var resolved = WhatsAppAgentActionRowsPolicy.ResolveLimits(new("limits", written), field, exact: true);
        Assert.True(resolved.IsSuccess, resolved.Error.Code);

        var result = WhatsAppAgentActionDraftPolicy.Apply(start, [resolved.Value]);
        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal(caps, result.Value.Limits.Customers);
        Assert.Equal(caps with { FormOffersPerDay = 1, ReofferDeclinedAfterDays = 3 }, result.Value.Limits.Internal);
        Assert.Equal("Internal", resolved.Value.Resolved!.Value[0].GetProperty("key").GetString());
    }

    private sealed class OfferedFormReader(ConversationAgentFormOptionRow? option) : IConversationAgentFormReader
    {
        public Task<PagedResult<ConversationAgentFormOptionRow>> ListAsync(PagedRequest page, ConversationCaseAudience? audience,
            CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<ConversationAgentFormOptionRow>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ConversationAgentFormOptionRow>>(option is not null && ids.Contains(option.Id) ? [option] : []);
    }
}
