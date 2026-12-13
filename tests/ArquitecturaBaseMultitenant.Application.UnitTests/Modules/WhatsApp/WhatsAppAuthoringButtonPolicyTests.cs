using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppAuthoringButtonPolicyTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 15, 0, 0, DateTimeKind.Utc);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData(0, (int)WhatsAppAuthoringButtonOutcome.Create)]
    [InlineData(1, (int)WhatsAppAuthoringButtonOutcome.Change)]
    [InlineData(2, (int)WhatsAppAuthoringButtonOutcome.Ignore)]
    public void Only_the_two_sealed_positions_have_authoring_effects(int position, int expected)
    {
        var item = Card();
        Assert.Equal((WhatsAppAuthoringButtonOutcome)expected, Decide(item, position: position));
    }

    [Fact]
    public void A_replaced_or_already_selected_card_cannot_write_twice()
    {
        var item = Card();
        Assert.Equal(WhatsAppAuthoringButtonOutcome.Replaced, Decide(item, latest: Guid.NewGuid()));
        Assert.True(item.Action.TrySelectButton(0));
        Assert.Equal(WhatsAppAuthoringButtonOutcome.Ignore, Decide(item));
    }

    [Fact]
    public void A_chat_that_was_manually_attended_does_not_create_even_when_the_input_restores_assistant_mode()
    {
        var item = Card();
        Assert.Equal(WhatsAppAttentionMode.Assistant, item.Chat.AttentionMode);
        Assert.Equal(WhatsAppAuthoringButtonOutcome.Manual, Decide(item, previouslyAssistant: false));
        item.Chat.ChangeAttention(WhatsAppAttentionMode.Person, false, null, Now.AddMinutes(1));
        Assert.Equal(WhatsAppAuthoringButtonOutcome.Manual, Decide(item));
    }

    [Fact]
    public void A_link_removed_or_reestablished_after_the_summary_cannot_apply_it()
    {
        var item = Card();
        var unlinked = WhatsAppConversationLink.CreateUnlinked(Guid.NewGuid(), item.Chat.Id, item.Sender.UserId,
            "Organización", "+541112345678", Now.AddHours(-2));
        Assert.Equal(WhatsAppAuthoringButtonOutcome.Unlinked, Decide(item with { Link = unlinked }));
        unlinked.Link(null, Now.AddMinutes(1));
        Assert.Equal(WhatsAppAuthoringButtonOutcome.Unlinked, Decide(item with { Link = unlinked }));
        Assert.Equal(WhatsAppAuthoringButtonOutcome.Unlinked,
            Decide(item with { Sender = new(Guid.NewGuid(), Now.AddHours(-1)) }));
        Assert.Equal(WhatsAppAuthoringButtonOutcome.Unlinked,
            Decide(item with { Sender = item.Sender with { VerifiedAtUtc = Now.AddMinutes(1) } }));
    }

    [Fact]
    public void A_different_owner_does_not_learn_that_a_newer_private_proposal_exists()
    {
        var item = Card();
        var otherOwner = item with { Sender = new(Guid.NewGuid(), Now.AddHours(-2)) };
        Assert.Equal(WhatsAppAuthoringButtonOutcome.Unlinked, Decide(otherOwner, latest: Guid.NewGuid()));
    }

    [Fact]
    public void The_encrypted_payload_must_match_the_action_id_turn_and_channel()
    {
        var item = Card();
        Assert.Equal(item.Proposal.Id, WhatsAppAuthoringButtonPolicy.Open(item.Action)?.Id);
        foreach (var malformed in new[]
        {
            item.Proposal with { Id = Guid.NewGuid() }, item.Proposal with { TurnId = Guid.NewGuid() },
            item.Proposal with { Channel = StructuredAuthoringChannel.Home },
        })
        {
            var action = Seal(item.Chat, item.Proposal.Id, item.Proposal.TurnId, malformed);
            Assert.Null(WhatsAppAuthoringButtonPolicy.Open(action));
        }
    }

    [Fact]
    public void A_reviewed_import_link_uses_the_original_seal_and_cannot_trigger_creation()
    {
        var item = Card();
        var catalogId = Guid.NewGuid();
        var organizationId = Guid.NewGuid();
        var spreadsheet = new StructuredAuthoringSpreadsheet(item.Sender.UserId, item.Chat.Id, item.Proposal.TurnId, Guid.NewGuid());
        var proposal = item.Proposal with
        {
            Kind = StructuredAuthoringKind.CatalogImport,
            CatalogId = catalogId,
            Spreadsheet = spreadsheet,
        };
        var action = Seal(item.Chat, proposal.Id, proposal.TurnId, proposal);

        Assert.Null(WhatsAppAuthoringButtonPolicy.Open(action));
        Assert.Equal(proposal.Id, WhatsAppAuthoringButtonPolicy.OpenImport(action)?.Id);
        Assert.Null(WhatsAppAuthoringButtonPolicy.OpenImport(Seal(item.Chat, proposal.Id, proposal.TurnId, proposal with { Spreadsheet = null })));
        var link = StructuredAuthoringReviewLink.ForCatalogImport(catalogId, organizationId, proposal);
        Assert.Equal($"/org/formularios/catalogos/{catalogId:D}?tenant={organizationId:D}&importTurn={proposal.TurnId:D}&importProposal={proposal.Id:D}", link);
        Assert.DoesNotContain(spreadsheet.AttachmentId.ToString("D"), link, StringComparison.Ordinal);
    }

    private static WhatsAppAuthoringButtonOutcome Decide(SealedCard item, int position = 0, Guid? latest = null, bool previouslyAssistant = true) =>
        WhatsAppAuthoringButtonPolicy.Decide(item.Action, item.Proposal, position, latest ?? item.Action.Id, previouslyAssistant,
            item.Chat, item.Sender, item.Link);

    private static SealedCard Card()
    {
        var account = Guid.NewGuid();
        var chat = WhatsAppChat.ForCustomer(Guid.NewGuid(), PhoneNumber.Create("+541112345678").Value, Guid.NewGuid(), Now.AddHours(-2));
        chat.SetInitialAttention(WhatsAppAttentionMode.Assistant);
        var empty = JsonSerializer.SerializeToElement(new { }, Json);
        var proposal = new StructuredAuthoringProposal(Guid.NewGuid(), Guid.NewGuid(), account, Now, StructuredAuthoringChannel.WhatsApp,
            StructuredAuthoringKind.Form, empty, empty);
        var link = WhatsAppConversationLink.Create(Guid.NewGuid(), chat.Id, account, null, "Organización", "+541112345678", Now.AddHours(-1));
        return new(Seal(chat, proposal.Id, proposal.TurnId, proposal), chat, new(account, Now.AddHours(-2)), link, proposal);
    }

    private static WhatsAppAssistantAction Seal(WhatsAppChat chat, Guid proposalId, Guid turn, StructuredAuthoringProposal proposal)
    {
        var details = new WhatsAppAssistantActionDetails("Resumen", null, null, [new("Crear"), new("Cambiar")]);
        var action = WhatsAppAssistantAction.Decide(chat.Id, turn, 0, "ProposeAuthoring", null, null, details.Write(), Now);
        action.SealAuthoringProposal(proposalId, JsonSerializer.Serialize(proposal, Json));
        action.SealDelivery(Guid.NewGuid(), Guid.NewGuid());
        Assert.True(action.MarkProviderAttempt(Now));
        return action;
    }

    private sealed record SealedCard(WhatsAppAssistantAction Action, WhatsAppChat Chat, WhatsAppAuthoringSender Sender,
        WhatsAppConversationLink Link, StructuredAuthoringProposal Proposal);
}
