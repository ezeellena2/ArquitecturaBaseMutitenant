using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppAssistantActionDetailsTests
{
    [Fact]
    public void Both_writing_and_reading_saved_action_details_bound_the_selected_fields()
    {
        var used = Enumerable.Range(0, ConversationAgentContractLimits.MaxUsedFields + 1)
            .Select(_ => new ConversationAgentUsedField(Guid.NewGuid(), Guid.NewGuid(), "Campo")).ToArray();
        var details = new WhatsAppAssistantActionDetails(null, "Motivo", used);
        Assert.Equal(used[..ConversationAgentContractLimits.MaxUsedFields], WhatsAppAssistantActionDetails.Read(details.Write())?.Used);
        Assert.Equal(used[..ConversationAgentContractLimits.MaxUsedFields],
            WhatsAppAssistantActionDetails.Read(JsonSerializer.Serialize(details))?.Used);
    }
}
